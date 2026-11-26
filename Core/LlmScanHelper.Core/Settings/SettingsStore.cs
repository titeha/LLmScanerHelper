using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Encodings.Web;
using LlmScanHelper.Models.Command;

namespace LlmScanHelper.Models.Settings
{
  /// <summary>Глобальные (железо/серверные) параметры.</summary>
  public sealed class GlobalParams
  {
    public string Host { get; set; } = AppDefaults.DefaultHost;
    public int Port { get; set; } = AppDefaults.DefaultPort;
    public string Devices { get; set; } = AppDefaults.DefaultDevices;

    // Резервы VRAM по ролям (JSON-имена изменены в v5: V100→Compute, RTX→Desktop).
    // Мосты старых имён — nullable, пишутся только пока не миграционированы;
    // перенос в новые поля делает шаг Migrate4To5 (см. SettingsMigrations.cs).
    public double ReserveComputeGiB { get; set; } = AppDefaults.SafeReserveComputeGiB;
    public double ReserveDesktopGiB { get; set; } = AppDefaults.SafeReserveDesktopGiB;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ReserveV100GiB { get; set; }   // мост миграции v4→v5
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ReserveRtxGiB { get; set; }    // мост миграции v4→v5

    public int ModeIndex { get; set; } = 0;            // 0 = AUTO, 1 = MANUAL (режим раскладки)
    public string SplitMode { get; set; } = "layer";
    public int ManualNgl { get; set; } = 0;
    public int Split0 { get; set; } = 3;
    public int Split1 { get; set; } = 1;

    public int Batch { get; set; } = AppDefaults.DefaultBatch;
    public int UBatch { get; set; } = AppDefaults.DefaultUBatch;
    public int Slots { get; set; } = AppDefaults.DefaultSlots;
    public int Threads { get; set; } = 0;
    public int ThreadsBatch { get; set; } = 0;
    public int CpuMaskBatch { get; set; } = 0;
    public int CpuStrictBatch { get; set; } = 0;

    public bool PromptCache { get; set; } = true;
    public int CacheReuse { get; set; } = AppDefaults.DefaultCacheReuse;
    public int SsePing { get; set; } = AppDefaults.DefaultSsePing;
    public int Timeout { get; set; } = AppDefaults.DefaultTimeout;
    public bool Perf { get; set; } = true;

    // Контекст / слоты / unified KV (S2). Нейтральные дефолты не меняют команду старого
    // профиля: Default tri-state и null-поля не эмитируются билдером (проверяется в S9).
    // Режим задания контекста. Mode ≠ ModeIndex (последний — режим раскладки).
    // Сериализация строкой (не ordinal) — см. решение по Q1/§4.1 п.4.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ContextMode Mode { get; set; } = ContextMode.TotalPool;
    // Единый KV-буфер: Default → флаг не эмитируется.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag UnifiedKv { get; set; } = TriStateFlag.Default;
    // Лимит контекста на слот (--kv-unified-per-slot). Null → не эмитировать.
    public int? PerSlotContextLimit { get; set; }

    // Кэш / выгрузка (tri-state + nullable). Дефолт Default / null → флаг не эмитируется.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag CacheIdleSlots { get; set; } = TriStateFlag.Default;
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag KvOffload { get; set; } = TriStateFlag.Default;
    public int? CacheRamMiB { get; set; }
    public int? CtxCheckpoints { get; set; }
    public int? CheckpointMinStep { get; set; }

    // Sampling (параметры разработчика)
    public bool SamplingEnabled { get; set; } = AppDefaults.DefaultSamplingEnabled;
    public double Temp { get; set; } = AppDefaults.DefaultTemp;
    public int TopK { get; set; } = AppDefaults.DefaultTopK;
    public double TopP { get; set; } = AppDefaults.DefaultTopP;
    public double MinP { get; set; } = AppDefaults.DefaultMinP;
    public double RepeatPenalty { get; set; } = AppDefaults.DefaultRepeatPenalty;
    public int RepeatLastN { get; set; } = AppDefaults.DefaultRepeatLastN;
    public double PresencePenalty { get; set; } = AppDefaults.DefaultPresencePenalty;
    public double FrequencyPenalty { get; set; } = AppDefaults.DefaultFrequencyPenalty;
    public int Seed { get; set; } = AppDefaults.DefaultSeed;
  }

  /// <summary>Переопределения для конкретной модели (ключ — полный путь файла).</summary>
  public sealed class ModelSettings
  {
    public string Alias { get; set; } = "";
    public bool AliasEdited { get; set; }             // алиас правился вручную — не перегенерировать
    public int Context { get; set; } = 0;             // 0 = использовать дефолт при загрузке
    public string KvK { get; set; } = "q8_0";
    public string KvV { get; set; } = "q8_0";
    public string Flash { get; set; } = "auto";

    // Способ загрузки весов / ленивое чтение (D1, по-модельно, Q4). "" = не эмитировать
    // (нейтральный дефолт — инвариант CONTEXT §5.3). Хранится по-модельно, как Flash.
    public string LoadMode { get; set; } = "";
    public string LazyMode { get; set; } = "";

    public bool MtpChecked { get; set; }
    public int DraftMax { get; set; } = 3;
    public int DraftMin { get; set; } = 0;
    public double DraftP { get; set; } = 0;
    public string DraftK { get; set; } = "q8_0";
    public string DraftV { get; set; } = "q8_0";

    // Внешняя MTP-голова (standalone draft, --spec-draft-model). Путь к файлу-черновику; null/пусто,
    // если голова не выбрана. Хранится по-модельно: внешняя голова привязана к конкретной модели.
    public string? ExternalMtpHeadPath { get; set; }

    // ТЗ2: режим рассуждений on/off/auto (ранее bool ReasoningChecked).
    public string ReasoningMode { get; set; } = AppDefaults.DefaultReasoningMode;
    // Мостик миграции из старых файлов (bool). После миграции в ReasoningMode — null.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ReasoningChecked { get; set; }
    public int ReasonBudget { get; set; } = 4096;
    public string ReasonBudgetMessage { get; set; } = "";   // пусто = дефолт из AppDefaults

    // Усиление/сохранение рассуждений (v5): tri-state preserve и отдельный уровень effort.
    // Дефолты нейтральны: Default + "" → флаги --reasoning-preserve / --reasoning-effort не эмитируются.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag ReasoningPreserve { get; set; } = TriStateFlag.Default;
    public string ReasoningEffort { get; set; } = "";   // "" = не задан

    public bool UseJinja { get; set; }                // --jinja: родной chat-шаблон GGUF (tools/agents)
    public bool JinjaEdited { get; set; }             // юзер переключал вручную — авто-детект не переопределяет

    public string MmprojPath { get; set; } = "";      // выбранный проектор
    public bool MmprojEnabled { get; set; }

    // Переопределения серверных параметров под модель (F6).
    // Ранее эти поля хранились в GlobalParams (один набор на всё приложение). F6 делает их
    // индивидуальными: VM читает/пишет их из профиля модели, а Global оставляет как шаблон
    // дефолтов для новых моделей (см. MigratePerModel и GetOrCreateModel).
    // Нейтральные дефолты (Default tri-state / null / AppDefaults) не меняют команду
    // нового профиля — билдер подставляет серверные дефолты (проверяется в S9).

    // Режим задания контекста + перслотный лимит / unified KV / кэш (аналогично GlobalParams).
    // Mode ≠ ModeIndex (последний — режим раскладки, остаётся глобальным).
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ContextMode Mode { get; set; } = ContextMode.TotalPool;
    public int? PerSlotContextLimit { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag KvOffload { get; set; } = TriStateFlag.Default;
    public int? CacheRamMiB { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag CacheIdleSlots { get; set; } = TriStateFlag.Default;
    // D2: выгрузка хост-тензоров (эмбеддинги/output_norm) на GPU. По-модельно.
    // Default → не эмитировать (дефолт llama.cpp — включён); On/Off → явно передать.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriStateFlag OpOffload { get; set; } = TriStateFlag.Default;

    // D3: кэш MoE-экспертов в CPU (--moe-cache-mib / --cpu-moe / --n-cpu-moe). По-модельно.
    // Нейтральные дефолты (null / false) не эмитируются билдером — строка нового профиля не меняется.
    public int? MoeCacheMiB { get; set; }
    public bool CpuMoe { get; set; }
    public int? NCpuMoe { get; set; }

    // D4: RoPE / YaRN (--rope-scaling / --rope-scale / --yarn-orig-ctx / 4 продвинутых, по-модельно).
    // Нейтральные дефолты ("" / null / 0) не эмитируются билдером — строка нового профиля не меняется
    // (инвариант CONTEXT §5.3). Wire-up в ApplyModelProfile/FillModelSettings — ниже в VM.
    public string RopeScaling { get; set; } = "";
    public double? RopeScale { get; set; }
    public int YarnOrigCtx { get; set; }
    public double? YarnExtFactor { get; set; }
    public double? YarnAttnFactor { get; set; }
    public double? YarnBetaSlow { get; set; }
    public double? YarnBetaFast { get; set; }

    // Нагрузка под модель (один набор на всё приложение → по-модельно).
    public int Batch { get; set; } = AppDefaults.DefaultBatch;
    public int UBatch { get; set; } = AppDefaults.DefaultUBatch;
    public int Slots { get; set; } = AppDefaults.DefaultSlots;
    public int Threads { get; set; } = 0;

    // Sampling (параметры разработчика): дефолты нейтральны, эмитятся только при активации.
    public bool SamplingEnabled { get; set; } = AppDefaults.DefaultSamplingEnabled;
    public double Temp { get; set; } = AppDefaults.DefaultTemp;
    public int TopK { get; set; } = AppDefaults.DefaultTopK;
    public double TopP { get; set; } = AppDefaults.DefaultTopP;
    public double MinP { get; set; } = AppDefaults.DefaultMinP;
    public double RepeatPenalty { get; set; } = AppDefaults.DefaultRepeatPenalty;
    public int RepeatLastN { get; set; } = AppDefaults.DefaultRepeatLastN;
    public double PresencePenalty { get; set; } = AppDefaults.DefaultPresencePenalty;
    public double FrequencyPenalty { get; set; } = AppDefaults.DefaultFrequencyPenalty;
    public int Seed { get; set; } = AppDefaults.DefaultSeed;
  }

  /// <summary>Корневой объект settings.json.</summary>
  public sealed class AppSettings
  {
    public string SettingsVersion { get; set; } = "5.1";
    // Корневые каталоги с моделями (ранее одна строка ModelsRoot).
    // Пустой по умолчанию; при старте без settings.json вьюмодель подставит дефолт.
    public List<string> Catalogs { get; set; } = new();
    public int SelectedCatalogIndex { get; set; } = 0;
    public string LastModelPath { get; set; } = "";
    // Устарело: ранее индекс выбранной вкладки (табы убраны — окна теперь модальные).
    // Значение по-прежнему сохраняется в settings.json ради совместимости.

    // Мостик для миграции из старых файлов (до нескольких каталогов), где корень
    // моделей хранился как строка ModelsRoot. После миграции обнуляется.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ModelsRoot { get; set; }

    public GlobalParams Global { get; set; } = new();

    // ТЗ1: общий список сообщений бюджета reasoning (переиспользуется между моделями).
    public List<string> ReasonBudgetMessages { get; set; } = [];

    public Dictionary<string, ModelSettings> PerModel { get; set; } =
      new(StringComparer.OrdinalIgnoreCase);

    // Каталог обнаруанных видеокарт (v5). Пустой по умолчанию. Только ХРАНИЛИЩЕ:
    // обнаружение/сопоставление/резолюция резерва — отдельные шаги (S8b/S9).
    public List<DeviceSettings> Devices { get; set; } = new();
  }

  /// <summary>
  /// Хранение параметров: JSON рядом с exe (portable-режим).
  /// Атомарная запись через tmp-файл; битый файл уводится в .bad.
  /// </summary>
  public sealed class SettingsStore
  {
    // Версия схемы, которую умеем писать. Сравнение для определения «чужой новее версии».
    private static readonly Version CurrentSchemaVersion = new(5, 1);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
      WriteIndented = true,
      DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // читаемая кириллица в файле
    };

    public AppSettings Settings { get; private set; } = new();

    /// <summary>
    /// True, если загружен файл с версией новее текущей: миграции v4→v5 не применялись,
    /// версия в файле не понижалась (см. Load). Save переписывает файл без downgrade'а версии.
    /// </summary>
    public bool LoadedFromNewerVersion { get; private set; }

    public string FilePath { get; }

    public SettingsStore() : this(Path.Combine(AppContext.BaseDirectory, "settings.json"))
    {
      // JSON рядом с exe — переносимый режим
    }

    // internal — для тестов миграции настроек из старых файлов.
    internal SettingsStore(string filePath)
    {
      FilePath = filePath;
    }

    public void Load()
    {
      try
      {
        if (!File.Exists(FilePath)) return;
        var json = File.ReadAllText(FilePath);

        AppSettings? parsed;
        try
        {
          parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
        }
        catch (JsonException)
        {
          // Частичная порча: пытаемся спасти всё, кроме битого PerModel.
          parsed = TryLoadPreservingGlobal(json);
        }

        if (parsed == null)
        {
          InvalidateBadFile();
          Settings = new AppSettings();
          return;
        }

        Settings = parsed;
        // словарь без компаратора при десериализации — восстановим
        Settings.PerModel = new Dictionary<string, ModelSettings>(
          Settings.PerModel, StringComparer.OrdinalIgnoreCase);

        // Неизвестная версия НОВЕЕ текущей: не ронять, загрузить что можно, но и не понижать
        // версию в файле (миграции v4→v5 не применяем — схема неизвестна). Фиксируем флаг.
        LoadedFromNewerVersion = IsNewerVersion(Settings.SettingsVersion);
        if (LoadedFromNewerVersion)
          return;

        // Явная последовательность миграций. Порядок зафиксирован тестом (SettingsV5MigrationTests).
        SettingsMigrations.MigrateCatalogs(Settings);
        SettingsMigrations.MigrateReasoning(Settings);
        SettingsMigrations.Migrate4To5(Settings);
        SettingsMigrations.MigratePerModel(Settings);

        // Q2 (B4): дешёвое обнуление унаследованного Global.PerSlotContextLimit. В реальном
        // settings.json Global.PerSlotContextLimit = 1024 (минимум слайдера «лимит на слот» —
        // утечка), и все 25 per-model профилей унаследовали его (MigratePerModel). В режиме
        // общего пула лимит на слот не эмитируется (B1), поэтому при загрузке обнуляем его в
        // Global, если режим не PerSlotLimit. Только в память (не в файл), без bump версии:
        // файл чистится только при сохранении пользователем. Режим PerSlotLimit — оставить.
        if (Settings.Global.Mode != ContextMode.PerSlotLimit && Settings.Global.PerSlotContextLimit is { } limit)
          Settings.Global.PerSlotContextLimit = null;
      }
      catch
      {
        InvalidateBadFile();
        Settings = new AppSettings();
      }
    }

    /// <summary>
    /// Fallback при порче PerModel: вырезаем из исходного текста битый член <c>PerModel</c> и
    /// десериализуем оставшееся как полноценный AppSettings. System.Text.Json парсит атомарно —
    /// битый PerModel роняет весь Deserialize, поэтому спасаем корень вручную (строково-ориентированный
    /// сканнер с учётом строк, экранирования и вложенных скобок). В битом корне — null (→ .bad).
    /// </summary>
    private AppSettings? TryLoadPreservingGlobal(string json)
    {
      try
      {
        string clean = StripMember(json, "PerModel");
        return JsonSerializer.Deserialize<AppSettings>(clean, JsonOpts);
      }
      catch (JsonException)
      {
        // Корень тоже бит — отдаём на полное падение (вниз → .bad).
        return null;
      }
    }

    /// <summary>
    /// Возвращает индекс открывающей кавычки члена <paramref name="member"/> на уровне корневого
    /// объекта (учёт строк, экранирования, вложенности и различия «ключ/значение»). Возвращает -1,
    /// если члена нет. Различие ключ/значение ходится по флагу expectKey (после «{»/«,» — ключ,
    /// после «:» — значение), поэтому совпадение в строке-значении не срабатывает.
    /// </summary>
    private static int FindTopLevelMember(string json, string member)
    {
      string key = "\"" + member + "\"";
      int i = 0, n = json.Length, depth = 0;
      bool inString = false, escaped = false, expectKey = false;
      while (i < n)
      {
        char c = json[i];
        if (inString)
        {
          if (escaped) escaped = false;
          else if (c == '\\') escaped = true;
          else if (c == '"') inString = false;
          i++; continue;
        }
        // Ключ на уровне корневого объекта: «"» + expectKey + depth == 1.
        if (c == '"' && expectKey && depth == 1 && json.AsSpan(i).StartsWith(key, StringComparison.OrdinalIgnoreCase))
          return i;
        switch (c)
        {
          case '"': inString = true; i++; continue;        // строка (ключ или значение)
          case '{': depth++; expectKey = true; i++; continue;
          case '[': depth++; expectKey = false; i++; continue;
          case '}': if (depth > 0) depth--; expectKey = false; i++; continue;
          case ':': expectKey = false; i++; continue;
          case ',': expectKey = true; i++; continue;
        }
        i++;
      }
      return -1;
    }

    /// <summary>Возвращает индекс сразу после значения, начинающегося в <paramref name="start"/>.
    /// Учитывает строки/экранирование и вложенные {}/[].</summary>
    private static int SkipValue(string json, int start)
    {
      while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
      char c = json[start];
      if (c == '"') return ReadStringEnd(json, start);
      if (c == '{' || c == '[')
      {
        char close = c == '{' ? '}' : ']';
        int i = start + 1, depth = 1;
        bool inString = false, escaped = false;
        while (i < json.Length)
        {
          char d = json[i];
          if (inString)
          {
            if (escaped) escaped = false;
            else if (d == '\\') escaped = true;
            else if (d == '"') inString = false;
            i++; continue;
          }
          if (d == '"') inString = true;
          else if (d == '{' || d == '[') depth++;
          else if (d == close && --depth == 0) return i + 1;
          i++;
        }
      }
      // Литерал/число: до разделителя или закрывающего знака.
      int k = start;
      while (k < json.Length)
      {
        char d = json[k];
        if (d == ',' || d == '}' || d == ']' || char.IsWhiteSpace(d)) return k;
        k++;
      }
      return json.Length;
    }

    /// <summary>Индекс после закрывающей кавычки строки (json[start] == "").</summary>
    private static int ReadStringEnd(string json, int start)
    {
      int i = start + 1;
      while (i < json.Length)
      {
        char c = json[i];
        if (c == '\\') { i += 2; continue; }
        if (c == '"') return i + 1;
        i++;
      }
      return json.Length;
    }

    /// <summary>
    /// Убирает из JSON один член объекта по имени (на нулевом уровне). Возвращает валидный JSON,
    /// если бит был только этот член. Комма перед членом тоже снимается.
    /// </summary>
    private static string StripMember(string json, string member)
    {
      int keyIndex = FindTopLevelMember(json, member);
      if (keyIndex < 0) return json;

      int colon = json.IndexOf(':', keyIndex);
      int valueStart = colon + 1;
      int valueEnd = SkipValue(json, valueStart);

      // Снимаем одну комму и пробелы перед открывающей кавычкой члена.
      int p = keyIndex - 1;
      while (p >= 0 && char.IsWhiteSpace(json[p])) p--;
      if (p >= 0 && json[p] == ',') p--;

      return json.Remove(p + 1, valueEnd - (p + 1));
    }

    /// <summary>Чья-то версия выше нашей (например «6.0»)? Пустая/нечитаемая строка — НЕ новее.</summary>
    private static bool IsNewerVersion(string? v)
    {
      if (string.IsNullOrWhiteSpace(v)) return false;
      if (!Version.TryParse(v, out var parsed)) return false;
      return parsed > CurrentSchemaVersion;
    }

    /// <summary>
    /// Перемещаем битый файл в <c>{path}.bad</c> (безопасная замена существующему .bad).
    /// Ошибки не пробрасываем — даже тут не роняем приложение.
    /// </summary>
    private void InvalidateBadFile()
    {
      try
      {
        string bad = FilePath + ".bad";
        if (File.Exists(bad)) File.Delete(bad);
        File.Move(FilePath, bad);
      }
      catch { /* не критично */ }
    }

    /// <summary>Атомарная запись на диск. Вызывается из любого потока.</summary>
    public void Save(AppSettings snapshot)
    {
      try
      {
        string dir = Path.GetDirectoryName(FilePath) ?? ".";
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        string tmp = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(snapshot, JsonOpts);
        File.WriteAllText(tmp, json);

        // Перезапись атомарно: tmp -> settings.json
        if (File.Exists(FilePath))
          File.Replace(tmp, FilePath, null);
        else
          File.Move(tmp, FilePath);
      }
      catch
      {
        // Ошибки записи не роняем приложение: попробуем в следующий раз.
      }
    }

    public ModelSettings GetOrCreateModel(string fullPath)
    {
      if (!Settings.PerModel.TryGetValue(fullPath, out var ms))
      {
        ms = new ModelSettings();
        // Новая модель: переносимые поля берём из глобального шаблона дефолтов (F6).
        // Аналог MigratePerModel для только что созданного профиля — новые модели наследуют
        // значения, которые юзер задавал глобально (после F6 Global = шаблон, а не источник).
        SettingsMigrations.ApplyGlobalDefaultsToModel(ms, Settings.Global);
        Settings.PerModel[fullPath] = ms;
      }
      return ms;
    }
  }
}
