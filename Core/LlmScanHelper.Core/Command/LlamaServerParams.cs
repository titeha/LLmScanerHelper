namespace LlmScanHelper.Models.Command;

/// <summary>
/// Все параметры для сборки строки llama-server. Чистый перенос данных:
/// имена свойств совпадают со свойствами MainViewModel, значения по умолчанию —
/// с дефолтами VM (единственный источник дефолтов — AppDefaults).
/// </summary>
public sealed record LlamaServerParams
{
  // Сервер
  public string Host { get; init; } = AppDefaults.DefaultHost;
  public int Port { get; init; } = AppDefaults.DefaultPort;

  // Устройства / режим раскладки
  public string DevicesText { get; init; } = AppDefaults.DefaultDevices;
  public int ModeIndex { get; init; } = 0;                 // 0 = AUTO (--fit on), 1 = MANUAL
  public string SplitMode { get; init; } = "layer";
  public int ManualNgl { get; init; } = 0;
  public int Split0 { get; init; } = 3;
  public int Split1 { get; init; } = 1;
  public double ReserveComputeGiB { get; init; } = AppDefaults.SafeReserveComputeGiB;
  public double ReserveDesktopGiB { get; init; } = AppDefaults.SafeReserveDesktopGiB;

  // Модель / алиас / mmproj
  public string AliasText { get; init; } = AppDefaults.DefaultAlias;
  public MmprojEntry? SelectedMmproj { get; init; }
  public string SelectedModelDisplayName { get; init; } = "";   // SelectedModel?.DisplayName ?? ""

  // Контекст / KV / батчи
  // ContextConfig — модель «контекст/слоты/unified KV» (S2). Если VM его не заполняет (до S9),
  // builder выводит конфиг из плоских Context/Slots ниже — это воспроизводит baseline.
  public ContextConfig? ContextConfig { get; init; }
  public int Context { get; init; } = AppDefaults.DefaultContext;
  public string KvK { get; init; } = "q8_0";
  public string KvV { get; init; } = "q8_0";
  public int Batch { get; init; } = AppDefaults.DefaultBatch;
  public int UBatch { get; init; } = AppDefaults.DefaultUBatch;
  public int Slots { get; init; } = AppDefaults.DefaultSlots;

  // Потоки / производительность
  public int Threads { get; init; } = 0;
  public int ThreadsBatch { get; init; } = 0;
  public int CpuMaskBatch { get; init; } = 0;
  public int CpuStrictBatch { get; init; } = 0;
  public string Flash { get; init; } = "auto";
  // Способ загрузки весов / ленивое чтение (по-модельно, Q4). "" = не эмитировать
  // (нейтральный дефолт — инвариант CONTEXT §5.3: строка baseline не меняется).
  public string LoadMode { get; init; } = "";
  public string LazyMode { get; init; } = "";
  public bool Perf { get; init; } = true;

  // Поведение сервера
  public int Timeout { get; init; } = AppDefaults.DefaultTimeout;
  public int SsePing { get; init; } = AppDefaults.DefaultSsePing;
  public bool PromptCache { get; init; } = true;
  public int CacheReuse { get; init; } = AppDefaults.DefaultCacheReuse;

  // Галочки (jinja / mmproj)
  public bool JinjaChecked { get; init; }
  public bool MmprojAvailable { get; init; }
  public bool MmprojChecked { get; init; }

  // Sampling — параметры разработчика (дефолты сервера)
  public bool SamplingEnabled { get; init; } = AppDefaults.DefaultSamplingEnabled;
  public double Temp { get; init; } = AppDefaults.DefaultTemp;
  public int TopK { get; init; } = AppDefaults.DefaultTopK;
  public double TopP { get; init; } = AppDefaults.DefaultTopP;
  public double MinP { get; init; } = AppDefaults.DefaultMinP;
  public double RepeatPenalty { get; init; } = AppDefaults.DefaultRepeatPenalty;
  public int RepeatLastN { get; init; } = AppDefaults.DefaultRepeatLastN;
  public double PresencePenalty { get; init; } = AppDefaults.DefaultPresencePenalty;
  public double FrequencyPenalty { get; init; } = AppDefaults.DefaultFrequencyPenalty;
  public int Seed { get; init; } = AppDefaults.DefaultSeed;

  // MTP (draft-mtp): встроенные слои модели
  public bool MtpAvailable { get; init; }
  public bool MtpChecked { get; init; }
  public int DraftMax { get; init; } = 3;
  public int DraftMin { get; init; } = 0;
  public double DraftP { get; init; } = 0;
  public string DraftK { get; init; } = "q8_0";
  public string DraftV { get; init; } = "q8_0";

  // Внешняя MTP-голова (standalone draft, --spec-draft-model). Тип определяется сканером по
  // заголовку GGUF головы (ModelEntry.ExternalMtpHeadKind); путь — лучший кандидат из
  // ModelEntry.ExternalMtpHeadPaths. Отличается от встроенной MTP (draft-mtp) — это отдельный
  // файл, а не слои модели. Дефолты (Unknown / пустой путь) НЕ меняют строку команды относительно
  // baseline (инвариант CONTEXT §5.3). Взаимоисключающие пути с встроенной MTP в builder (else-if).
  public ExternalMtpHeadKind ExternalMtpHeadKind { get; init; } = ExternalMtpHeadKind.Unknown;
  public string ExternalMtpHeadPath { get; init; } = "";

  // Reasoning
  public string ReasoningMode { get; init; } = AppDefaults.DefaultReasoningMode;
  // --reasoning-preserve: Default → не эмитировать (дефолт runtime — enabled); On/Off →
  // явно передать положение. Решение владельца: привязки к on/auto нет — эмитируется при
  // tri-state ≠ Default whenever модель поддерживает reasoning (см. LlamaServerCommandBuilder).
  public TriStateFlag ReasoningPreserve { get; init; } = TriStateFlag.Default;
  // --op-offload / --no-op-offload: выгрузка хост-тензоров (эмбеддинги/output_norm) на GPU.
  // Default → не эмитировать (дефолт llama.cpp — включён); On/Off → явно передать положение.
  // common/arg.cpp:2908-2914. По-модельно (TriStateFlag, дефолт Default).
  public TriStateFlag OpOffload { get; init; } = TriStateFlag.Default;

  // D3: кэш MoE-экспертов в CPU (--moe-cache-mib / --cpu-moe / --n-cpu-moe, common/arg.cpp:2711-2736).
  // MoeCacheMiB: null / <=0 → не эмитировать (дефолт — без лимита); CpuMoe: false → не эмитировать;
  // NCpuMoe: null → не эмитировать. По-модельно (в LlamaServerParams.ModelSettings-перенос).
  public int? MoeCacheMiB { get; init; }
  public bool CpuMoe { get; init; }
  public int? NCpuMoe { get; init; }

  // RoPE / YaRN (common/arg.cpp:2285-2348). По-модельно (в LlamaServerParams.ModelSettings-перенос).
  // Нейтральные дефолты → «ничего», строка baseline не меняется (инвариант CONTEXT §5.3).
  //   RopeScaling: "" = не эмитировать (сервер берёт из GGUF/дефолт linear); иное → --rope-scaling <type>.
  //   RopeScale: null = не эмитировать; иначе --rope-scale N. Если тип не задан (RopeScaling==""),
  //     подставляется --rope-scaling yarn (иначе --rope-scale при linear/дефолте не даёт YaRN).
  //   YarnOrigCtx: 0 = не эмитировать; иначе --yarn-orig-ctx N.
  //   YarnExtFactor/AttnFactor/BetaSlow/BetaFast: null = не эмитировать; иначе --yarn-... <N>.
  public string RopeScaling { get; init; } = "";
  public double? RopeScale { get; init; }
  public int YarnOrigCtx { get; init; }
  public double? YarnExtFactor { get; init; }
  public double? YarnAttnFactor { get; init; }
  public double? YarnBetaSlow { get; init; }
  public double? YarnBetaFast { get; init; }

  public int ReasonBudget { get; init; } = 4096;
  public string ReasonBudgetMessage { get; init; } = AppDefaults.DefaultReasonBudgetMessage;

  // GPU (для fit-targets и предупреждений)
  public IReadOnlyList<GpuDeviceInfo> Gpus { get; init; } = Array.Empty<GpuDeviceInfo>();
}
