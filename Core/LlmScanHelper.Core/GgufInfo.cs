using LlmScanHelper.Capabilities;
using LlmScanHelper.Models.Gguf;

namespace LlmScanHelper.Models
{
  /// <summary>Вердикт по tool-calls (агентная работа) на основе GGUF-метаданных.</summary>
  public enum ToolSupportKind
  {
    Unknown = 0,   // шаблона нет в GGUF — llama-server подберёт встроенный
    No = 1,        // chat-шаблон есть, но работы с tools в нём нет
    Yes = 2        // chat-шаблон содержит обработку tools/tool_calls
  }

  /// <summary>
  /// Тензор файла GGUF в том виде, в котором он лежит в tensor-info.
  /// Размер (<see cref="Bytes"/>) считается по формуле ggml через <see cref="GgmlTypes.Bytes"/>,
  /// а не по дельте offset'ов (дельта включает padding и хвост файла).
  /// Для типа вне таблицы S1 <see cref="Bytes"/> = 0 (размер неизвестен).
  /// </summary>
  internal readonly record struct GgufTensorInfo(string Name, long[] Dims, uint TypeId, long Offset, long Bytes);

  /// <summary>Состояние набора шардов после агрегации (S4).</summary>
  public enum SplitStatus
  {
    NotApplicable = 0, // одиночный файл
    Complete = 1,      // все шарды найдены, расхождений нет
    Incomplete = 2,    // не хватает шардов из split.count
    Mismatch = 3       // split.no / дубликаты тензоров / контрольные числа
  }

  // ========================== Парсер GGUF ==========================
  // GgufInfo — DTO/фасад: низкоуровневое чтение в GgufBinaryReader, типизированные метаданные —
  // в GgufMetadata, классификация тензоров — в GgufTensorAccounting, способности — в
  // ModelCapabilityAnalyzer. Размер тензора — по таблице S1, а не по дельте offset'ов;
  // границы data section проверяются строгим инвариантом padding'а (см. GgufBinaryReader).
  public sealed class GgufInfo
  {
    public string Arch { get; set; } = "llama";
    public int BlockCount { get; set; }
    public long ContextLength { get; set; }

    // D5: «что заявлено в GGUF» для RoPE/YaRN (llama-arch.cpp:370-378).
    //   Ключи: {arch}.rope.scaling.type, {arch}.rope.scaling.original_context_length,
    //   {arch}.rope.freq_base. Нейтральные дефолты: null (ключ отсутствует) / 0 (число нечитаемо)
    //   — значит «в GGUF не заявлено», а сервер подставит линейный RoPE / freq_base 1e7 / ctx из
    //   context_length. DTO остаётся settable для тестов (как ContextLength).
    public string? RopeScalingType { get; set; }        // тип масштабирования (none/linear/yarn), null = нет в GGUF
    public long? RopeOrigCtx { get; set; }              // original_context_length, null = нет в GGUF
    public double RopeFreqBase { get; set; }            // rope.freq_base, 0 = нет в GGUF

    public long KvHeads { get; set; }
    public long HeadDim { get; set; }
    public long EmbdSize { get; set; }
    public long MtpSize { get; set; }

    /// <summary>lm_head (<c>output.weight</c>) и выходная норма (<c>output_norm.*</c>) — отдельная статья (D9).</summary>
    public long OutputHeadSize { get; set; }

    /// <summary>
    /// Совместимость (до S9): поддерживает ли модель reasoning. Остаётся settable — тесты строят
    /// <c>GgufInfo</c> object-initializer'ом. При разборе реального GGUF вычисляется из
    /// <see cref="Reasoning"/> (точнее прежней эвристики), но сеттер сохраняется для обратной совместимости.
    /// </summary>
    public bool HasReasoning { get; set; }

    // Детали MTP: тип реализации и сколько доп. токенов модель предсказывает за шаг
    // (число MTP-слоёв). "" / "нет", если MTP не найден; токены 0 = не удалось выяснить.
    public string MtpKind { get; set; } = "";           // nextn | mtp | extra (blk.N сверх block_count)
    public int MtpTokens { get; set; }

    // Tool-calls (агентная работа): chat-шаблон + спец-токены словаря
    public bool HasChatTemplate { get; set; }
    public ToolSupportKind ToolSupport { get; set; }
    public string ToolEvidence { get; set; } = "";
    public long[] LayerSize { get; set; } = Array.Empty<long>();
    public long FileSize { get; set; }

    // S2: честный учёт байт и контроль целостности.
    public long UnknownBytes { get; set; }        // известный тип, но имя вне Layer/Embd/MTP/output head
    public int UnknownTensors { get; set; }       // число таких тензоров
    public int UnknownTypeTensors { get; set; }   // тензоры с типом вне таблицы S1 (размер неизвестен)
    public string IntegrityNote { get; set; } = ""; // пусто = инвариант padding'а соблюдён

    // Тензоры файла (для S4/S5) и границы data section.
    internal IReadOnlyList<GgufTensorInfo> Tensors { get; set; } = Array.Empty<GgufTensorInfo>();
    internal long HeaderEnd { get; set; }
    internal long DataStart { get; set; }

    // S4: агрегация шардов.
    public SplitStatus SplitStatus { get; set; } = SplitStatus.NotApplicable;
    public IReadOnlyList<string> MissingShardPaths { get; set; } = Array.Empty<string>();
    public long PayloadBytes { get; set; }         // Σ nbytes (по агрегату)
    public bool HasSplitKeys { get; set; }         // в метаданных был split.count
    public int SplitNo { get; set; } = -1;         // значение split.no файла (0-based)
    public int SplitCount { get; set; } = -1;      // значение split.count
    public int SplitTensorsCount { get; set; } = -1; // значение split.tensors.count
    public int FileType { get; set; } = -1;        // general.file_type (llama_ftype), -1 если ключа нет

    /// <summary>Разделённые способности шаблона к reasoning (S4). По умолчанию — «нет шаблона» (Unknown).</summary>
    public ReasoningCapabilities Reasoning { get; set; } = ReasoningUnknown;

    public bool HasMtp => MtpSize > 0;

    /// <summary>
    /// E2: присутствует ли тензор MTP-головы <c>blk.&lt;block_count-1&gt;.nextn.eh_proj.weight</c> —
    /// точный признак draft-mtp (llama.cpp common_speculative_types_from_gguf,
    /// common/speculative.cpp:2529-2554). Вычисляемое get-only: работает и для одиночного файла,
    /// и для агрегата шардов, т.к. <see cref="Tensors"/> заполнен в обоих путях (в т.ч. в
    /// GgufModelReader.Aggregate, который вне разрешённых файлов E2). BlockCount == 0 → false
    /// (метаданные шард-0 недоступны, утверждать нечего).
    /// </summary>
    public bool HasNextnEhProj =>
      BlockCount > 0 && Tensors.Any(t => t.Name == $"blk.{BlockCount - 1}.nextn.eh_proj.weight");

    /// <summary>«Нет шаблона» — общий неизменяемый вердикт Unknown для DTO, собираемых в тестах без Reasoning.</summary>
    internal static readonly ReasoningCapabilities ReasoningUnknown = CreateUnknownReasoning();

    private static ReasoningCapabilities CreateUnknownReasoning()
    {
      var evidence = Array.Empty<EvidenceItem>();
      var unknown = new CapabilityVerdict(CapabilityState.Unknown, evidence, ConfidenceLevel.Low);
      return new ReasoningCapabilities(unknown, unknown, unknown,
        Array.Empty<string>(), evidence, ConfidenceLevel.Low, Array.Empty<string>());
    }

    /// <summary>Тонкая обёртка: одиночная модель или агрегат шардов (S4).</summary>
    public static GgufInfo Read(string path) => GgufModelReader.Read(path);

    /// <summary>
    /// Разбор одного GGUF-файла (S2). Не агрегирует шарды — для этого <see cref="GgufModelReader"/>.
    /// </summary>
    internal static GgufInfo ParseSingle(string path)
    {
      var file = GgufBinaryReader.Read(path);
      var g = new GgufInfo
      {
        FileSize = file.FileSize,
        HeaderEnd = file.HeaderEnd,
        DataStart = file.DataStart,
        IntegrityNote = file.IntegrityNote,
        Tensors = file.Tensors,
      };

      var meta = new GgufMetadata(file.Kv);

      g.Arch = meta.GetString("general.architecture") ?? "llama";
      g.BlockCount = (int)meta.GetInt64(g.Arch + ".block_count");
      g.ContextLength = meta.GetInt64(g.Arch + ".context_length", 32768);

      // D5: «что заявлено в GGUF» для RoPE/YaRN (llama-arch.cpp:370-378).
      //   Ключи namespaced архитектурой ({arch}....). Нейтральные дефолты: null (ключ нет)
      //   / 0 (число нечитаемо) — значит «в GGUF не заявлено».
      //   - scaling.type — строка → GetString (null, если ключа нет).
      //   - original_context_length — int64 → TryGet (GetString вернул бы null даже для
      //     присутствующего числа, т.к. значение лежит не как строка).
      //   - freq_base — double → GetNumber (0, если ключа нет).
      g.RopeScalingType = meta.GetString(g.Arch + ".rope.scaling.type");
      var origCtx = meta.TryGet(g.Arch + ".rope.scaling.original_context_length", out var origCtxRaw)
        && origCtxRaw is long origCtxLong ? (long?)origCtxLong : null;
      g.RopeOrigCtx = origCtx;
      g.RopeFreqBase = meta.GetNumber(g.Arch + ".rope.freq_base", 0);

      // D1: реальные ключи — {arch}.attention.head_count[_kv]; legacy {arch}.head_count[_kv]
      // — только как fallback (порядок обязателен). 0/отрицательные значения трактуются как
      // «ключа нет» (голов всегда ≥ 1), поэтому деления на ноль в fallback'е key_length не возникает.
      long heads = HeadOrDefault(meta, g.Arch + ".attention.head_count",
                    HeadOrDefault(meta, g.Arch + ".head_count", 1));
      g.KvHeads = HeadOrDefault(meta, g.Arch + ".attention.head_count_kv",
                    HeadOrDefault(meta, g.Arch + ".head_count_kv", heads));

      long emb = meta.GetInt64(g.Arch + ".embedding_length", 4096);
      long keyLength = meta.GetInt64(g.Arch + ".attention.key_length", 0);
      g.HeadDim = keyLength > 0 ? keyLength : (heads > 0 ? emb / heads : 128);

      // split.*: контрольные числа набора шардов (S4, §2).
      long splitCount = meta.GetInt64("split.count", -1);
      if (splitCount >= 0)
      {
        g.HasSplitKeys = true;
        g.SplitCount = (int)splitCount;
      }
      g.SplitNo = (int)meta.GetInt64("split.no", -1);
      g.SplitTensorsCount = (int)meta.GetInt64("split.tensors.count", -1);
      g.FileType = (int)meta.GetInt64("general.file_type", -1);

      // Способности (S4): все tokenizer.chat_template* + спец-токены словаря.
      var caps = ModelCapabilityAnalyzer.Analyze(meta);
      g.Reasoning = caps.Reasoning;
      g.HasReasoning = caps.Reasoning.SupportsReasoning.State == CapabilityState.Yes;
      g.HasChatTemplate = caps.HasChatTemplate;
      g.ToolSupport = caps.Tools.Support;
      g.ToolEvidence = caps.Tools.Evidence;

      // Классификация байт по списку тензоров.
      g.ApplyAccounting(GgufTensorAccounting.Classify(g.BlockCount, file.Tensors));

      return g;
    }

    /// <summary>Переносит результат классификации тензоров в DTO (одиночный файл или агрегат).</summary>
    internal void ApplyAccounting(TensorAccounting a)
    {
      EmbdSize = a.EmbdSize;
      MtpSize = a.MtpSize;
      OutputHeadSize = a.OutputHeadSize;
      UnknownBytes = a.UnknownBytes;
      UnknownTensors = a.UnknownTensors;
      UnknownTypeTensors = a.UnknownTypeTensors;
      PayloadBytes = a.PayloadBytes;
      MtpKind = a.MtpKind;
      MtpTokens = a.MtpTokens;
      LayerSize = a.LayerSize;
    }

    /// <summary>Число голов: значение ключа, если оно положительно, иначе fallback.</summary>
    private static long HeadOrDefault(GgufMetadata m, string key, long fallback)
    {
      long v = m.GetInt64(key, 0);
      return v > 0 ? v : fallback;
    }
  }
}
