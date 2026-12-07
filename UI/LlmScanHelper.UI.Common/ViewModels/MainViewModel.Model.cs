using System.Collections.ObjectModel;
using System.IO;

using System;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.Texts;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Частичный класс: информация о модели, загрузка модели, мультимодальность (mmproj),
  /// способности к reasoning/preserve/effort (S9).
  /// </summary>
  public sealed partial class MainViewModel
  {
    // ==================== Информация о модели ====================

    private string _infoArch = "-";
    public string InfoArch { get => _infoArch; private set => Set(ref _infoArch, value); }

    private string _infoBlocks = "-";
    public string InfoBlocks { get => _infoBlocks; private set => Set(ref _infoBlocks, value); }

    private string _infoMaxCtx = "-";
    public string InfoMaxCtx { get => _infoMaxCtx; private set => Set(ref _infoMaxCtx, value); }

    private string _infoFileSize = "-";
    public string InfoFileSize { get => _infoFileSize; private set => Set(ref _infoFileSize, value); }

    private string _infoMtp = "-";
    public string InfoMtp { get => _infoMtp; private set => Set(ref _infoMtp, value); }

    private string _infoTools = "-";
    public string InfoTools { get => _infoTools; private set => Set(ref _infoTools, value); }

    private string _infoToolsFull = "-";
    public string InfoToolsFull { get => _infoToolsFull; private set => Set(ref _infoToolsFull, value); }

    private string _infoToolsTooltip = "";
    public string InfoToolsTooltip { get => _infoToolsTooltip; private set => Set(ref _infoToolsTooltip, value); }

    private string _infoMultimodal = "-";
    public string InfoMultimodal { get => _infoMultimodal; private set => Set(ref _infoMultimodal, value); }

    private string _infoReasoning = "-";
    public string InfoReasoning { get => _infoReasoning; private set => Set(ref _infoReasoning, value); }

    // D5: инфо-строка «что заявлено в GGUF» для RoPE/YaRN (rope.scaling.type /
    // rope.scaling.original_context_length / rope.freq_base). Читается из GgufInfo; дефолты
    // сервера — linear / 1e7 / context_length.
    private string _infoRope = "-";
    public string InfoRope { get => _infoRope; private set => Set(ref _infoRope, value); }

    // Способности preserve / effort — отдельными строками (S9). Tri-state «да/нет/?», как reasoning.
    private string _infoPreserving = "-";
    public string InfoPreserving { get => _infoPreserving; private set => Set(ref _infoPreserving, value); }

    private string _infoEffort = "-";
    public string InfoEffort { get => _infoEffort; private set => Set(ref _infoEffort, value); }

    // Доказательства вердиктов — в тултипах (evidence + уверенность), см. ToolTips.*Detect.
    private string _infoReasoningTooltip = "";
    public string InfoReasoningTooltip { get => _infoReasoningTooltip; private set => Set(ref _infoReasoningTooltip, value); }

    private string _infoPreservingTooltip = "";
    public string InfoPreservingTooltip { get => _infoPreservingTooltip; private set => Set(ref _infoPreservingTooltip, value); }

    private string _infoEffortTooltip = "";
    public string InfoEffortTooltip { get => _infoEffortTooltip; private set => Set(ref _infoEffortTooltip, value); }

    // Вердикты способностей (из GgufInfo.Reasoning) — для включения управления и reason-lock (S9).
    private CapabilityState _reasoningState = CapabilityState.Unknown;
    private CapabilityState _preserveState = CapabilityState.Unknown;
    private CapabilityState _effortState = CapabilityState.Unknown;
    private IReadOnlyList<string> _supportedEfforts = Array.Empty<string>();

    // Пользовательские настройки (модельные) — сохраняются в ModelSettings (S9, §4.3).
    // Preserve: tri-state (Default/On/Off). Unknown ≠ No — авто-подстановка роли не трогаем.
    private TriStateFlag _reasoningPreserve = TriStateFlag.Default;
    public TriStateFlag ReasoningPreserve
    {
      get => _reasoningPreserve;
      set { if (Set(ref _reasoningPreserve, value)) SaveSoon(); }
    }

    // D2: выгрузка хост-тензоров (эмбеддинги/output_norm) на GPU. Tri-state (Default/On/Off),
    // по-модельно. Unknown-подобных состояний нет — Default/On/Off прямо эмитятся билдером.
    private TriStateFlag _opOffload = TriStateFlag.Default;
    public TriStateFlag OpOffload
    {
      get => _opOffload;
      set { if (Set(ref _opOffload, value)) SaveSoon(); }
    }

    // D3: кэш MoE-экспертов в CPU (--moe-cache-mib / --cpu-moe / --n-cpu-moe). По-модельно.
    // Нейтральные дефолты (null / false) → эмиссия «ничего» (см. builder). SaveSoon — отложенное
    // сохранение в профиль модели.
    private int? _moeCacheMiB;
    public int? MoeCacheMiB
    {
      get => _moeCacheMiB;
      set { if (Set(ref _moeCacheMiB, value)) SaveSoon(); }
    }
    private bool _cpuMoe;
    public bool CpuMoe
    {
      get => _cpuMoe;
      set { if (Set(ref _cpuMoe, value)) SaveSoon(); }
    }
    private int? _ncpuMoe;
    public int? NCpuMoe
    {
      get => _ncpuMoe;
      set { if (Set(ref _ncpuMoe, value)) SaveSoon(); }
    }

    // D3: координация UI-комбо «Эксперты в CPU» (3 состояния) → CpuMoe + NCpuMoe. Это UI-координация:
    //   0 = авто → CpuMoe=false, NCpuMoe=null (ничего не эмитируется);
    //   1 = все  → CpuMoe=true, NCpuMoe=null (--cpu-moe);
    //   2 = первые N → CpuMoe=true, NCpuMoe=NCpuMoe (--cpu-moe --n-cpu-moe N).
    // В профиль модели сериализуется только CpuMoe/NCpuMoe (см. ModelSettings), это свойство — нет.
    private int _moeCoeMode = 0;
    public int MoeCoeMode
    {
      get => _moeCoeMode;
      set
      {
        if (_moeCoeMode == value) return;
        _moeCoeMode = value;
        switch (value)
        {
          case 1: NCpuMoe = null; CpuMoe = true; break;   // все
          case 2: CpuMoe = true; break;                    // первые N (число — из NCpuMoe)
          default: NCpuMoe = null; CpuMoe = false; break;  // авто
        }
        Set(ref _isMoeFirstNEnabled, value == 2);
      }
    }
    // UI: поле N активно только в режиме «первые N» (MoeCoeMode == 2). Производное, по-модельно не
    // хранится — только для включения числового поля N в интерфейсе.
    private bool _isMoeFirstNEnabled;
    public bool IsMoeFirstNEnabled
    {
      get => _isMoeFirstNEnabled;
      set => Set(ref _isMoeFirstNEnabled, value);
    }

    // D4: RoPE / YaRN (по-модельно). Нейтральные дефолты ("" / null / 0) → эмиссия «ничего» (см. builder).
    // SaveSoon — отложенное сохранение в профиль модели. Порядок свойств = порядок в ModelSettings.
    private string _ropeScaling = "";
    public string RopeScaling
    {
      get => _ropeScaling;
      set { if (Set(ref _ropeScaling, value)) SaveSoon(); }
    }
    private double? _ropeScale;
    public double? RopeScale
    {
      get => _ropeScale;
      set { if (Set(ref _ropeScale, value)) SaveSoon(); }
    }
    // D4: строковое представление комбо «масштаб RoPE» (привязано по Text к IsEditable-комбо).
    // «по умолчанию»/пусто ↔ null; иначе парсится в RopeScale. Формат «0.##» как у билдера
    // (RopeScale = 2.0 → «2» → строка «--rope-scale 2»). Изменяется только при правке юзером;
    // при загрузке профиля _ropeScaleText ставится напрямую в ApplyModelProfile.
    private string _ropeScaleText = "по умолчанию";
    public string RopeScaleText
    {
      get => _ropeScaleText;
      set
      {
        if (string.Equals(_ropeScaleText, value, StringComparison.Ordinal))
          return;
        _ropeScaleText = value;
        _ropeScale = TryParseRopeScale(value);   // напрямую: комбо связанно по RopeScaleText, не по RopeScale
        Set(ref _ropeScaleText, value);
        SaveSoon();
      }
    }
    private static double? TryParseRopeScale(string? value) =>
      string.IsNullOrWhiteSpace(value) || value == "по умолчанию"
        ? (double?)null
        : double.TryParse(value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? (double?)v : null;
    private static string RopeScaleToText(double? v) =>
      v.HasValue ? v.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "по умолчанию";
    private int _yarnOrigCtx;
    public int YarnOrigCtx
    {
      get => _yarnOrigCtx;
      set { if (Set(ref _yarnOrigCtx, value)) SaveSoon(); }
    }
    // Продвинутые YaRN: дефолт -1 = «не эмитировать» (конвенция UI; в билдер/настройки приходит null).
    private double? _yarnExtFactor = -1;
    public double? YarnExtFactor
    {
      get => _yarnExtFactor;
      set { if (Set(ref _yarnExtFactor, value)) SaveSoon(); }
    }
    private double? _yarnAttnFactor = -1;
    public double? YarnAttnFactor
    {
      get => _yarnAttnFactor;
      set { if (Set(ref _yarnAttnFactor, value)) SaveSoon(); }
    }
    private double? _yarnBetaSlow = -1;
    public double? YarnBetaSlow
    {
      get => _yarnBetaSlow;
      set { if (Set(ref _yarnBetaSlow, value)) SaveSoon(); }
    }
    private double? _yarnBetaFast = -1;
    public double? YarnBetaFast
    {
      get => _yarnBetaFast;
      set { if (Set(ref _yarnBetaFast, value)) SaveSoon(); }
    }

    // Effort: строка (серверный список или произвольное значение). Пусто = не задан.
    private string _reasoningEffort = "";
    public string ReasoningEffort
    {
      get => _reasoningEffort;
      set { if (Set(ref _reasoningEffort, value)) SaveSoon(); }
    }

    /// <summary>Поддержка preserve подтверждена шаблоном (не Unknown) — можно не блокируя выбирать.</summary>
    public bool IsReasoningPreserveConfirmed => _preserveState != CapabilityState.Unknown;

    /// <summary>Причина блокировки preserve (пусто, если подтверждено) — по образцу MtpLockReason.</summary>
    public string PreserveLockReason =>
      IsReasoningPreserveConfirmed ? "" : "Поддержание reasoning не подтверждено шаблоном (вердикт ≠ «нет»).";

    /// <summary>Модель поддерживает effort (вердикт ≠ «нет»). Поле Effort скрывается, если не поддерживается.</summary>
    public bool ReasoningEffortAvailable => _effortState == CapabilityState.Yes;

    /// <summary>Список effort определён автоматически (supported + непустой список).</summary>
    public bool IsReasoningEffortKnown => _effortState == CapabilityState.Yes && _supportedEfforts.Count > 0;

    /// <summary>Причина, почему список effort не ограничен (пусто, если список известен).</summary>
    public string EffortLockReason =>
      IsReasoningEffortKnown ? "" : "Список effort не определён автоматически — значение может быть серверным.";
    // Новые свойства для имени файла и квантования
    private string _infoFileName = "-";
    public string InfoFileName { get => _infoFileName; private set => Set(ref _infoFileName, value); }

    private string _infoQuantization = "-";
    public string InfoQuantization { get => _infoQuantization; private set => Set(ref _infoQuantization, value); }

    // Тултип строки «Квантование»: источник значения + bpw + распределение типов + заметки (S6).
    private string _infoQuantizationTooltip = "";
    public string InfoQuantizationTooltip { get => _infoQuantizationTooltip; private set => Set(ref _infoQuantizationTooltip, value); }

    // Строка «Файлы шарда»: «1 файл» / «N файлов (shards)» (S6).
    private string _infoShards = "-";
    public string InfoShards { get => _infoShards; private set => Set(ref _infoShards, value); }

    // Предупреждение строки «Файлы шарда»: ⚠ + список отсутствующих шардов (или пусто) (S6).
    private string _infoShardWarning = "";
    public string InfoShardWarning { get => _infoShardWarning; private set => Set(ref _infoShardWarning, value); }

    // Строка «Не учтено»: «не учтено N GiB» из UnknownBytes, только если > 0 (S6, Q5).
    private string _infoUnaccounted = "";
    public string InfoUnaccounted { get => _infoUnaccounted; private set => Set(ref _infoUnaccounted, value); }

    // ==================== Загрузка модели ====================

    private async Task LoadModelAsync(ModelEntry? m)
    {
      int seq = ++_loadSeq;
      _gguf = null;

      if (m == null)
      {
        _currentPath = null;
        InfoArch = InfoBlocks = InfoMaxCtx = InfoFileSize = InfoMtp = InfoTools =
          InfoToolsFull = InfoMultimodal = InfoReasoning = InfoRope = "-";
        InfoQuantization = InfoShards = InfoShardWarning = InfoUnaccounted = "-";
        InfoToolsTooltip = "";
        // Способности: очистить tri-state строки и доказательства, вернуть вердикты в «неизвестно».
        InfoPreserving = InfoEffort = "-";
        InfoReasoningTooltip = InfoPreservingTooltip = InfoEffortTooltip = "";
        _reasoningState = _preserveState = _effortState = CapabilityState.Unknown;
        _supportedEfforts = Array.Empty<string>();
        ReasoningPreserve = TriStateFlag.Default;
        ReasoningEffort = "";
        MtpAvailable = false;
        MtpChecked = false;
        _externalMtpHeadCandidates = Array.Empty<string>();
        OnPropertyChanged(nameof(HasExternalMtpHead));
        OnPropertyChanged(nameof(IsMtpSectionVisible));
        ExternalMtpHeadPath = null;
        ReasoningAvailable = false;
        ReasoningMode = AppDefaults.DefaultReasoningMode;
        _suppressReasonMsgEdit = true;
        ReasonBudgetMessage = AppDefaults.DefaultReasonBudgetMessage;
        _suppressReasonMsgEdit = false;
        JinjaChecked = false;
        JinjaAvailable = false;
        MmprojAvailable = false;
        MmprojChecked = false;
        MmprojFiles.Clear();
        StatusText = "Модель не выбрана";
        return;
      }

      GgufInfo g;
      try
      {
        g = await Task.Run(() => GgufInfo.Read(m.FullPath));
      }
      catch (Exception ex)
      {
        if (seq != _loadSeq)
          return;
        StatusText = "Ошибка: " + ex.Message;
        return;
      }

      if (seq != _loadSeq)
        return; // уже выбрана другая модель

      _gguf = g;
      _currentPath = m.FullPath;

      ApplyModelProfile(m, g);

      UpdateFitTargets();
      UpdateLayerEstimate();
      SaveSoon();
    }

    /// <summary>Применить сохранённый профиль модели (или дефолты) ко всем параметрам.</summary>
    private void ApplyModelProfile(ModelEntry m, GgufInfo g)
    {
      var ms = _store.GetOrCreateModel(m.FullPath);

      _suppressSave = true;
      try
      {
        MaxContext = (int)Math.Min(int.MaxValue, Math.Max(32768, g.ContextLength));

        Context = ms.Context > 0
          ? Math.Clamp(ms.Context, 1024, MaxContext)
          : Math.Min(AppDefaults.DefaultContext, MaxContext);

        if (KvOptions.Contains(ms.KvK))
          KvK = ms.KvK;
        else
          KvK = "q8_0";
        if (KvOptions.Contains(ms.KvV))
          KvV = ms.KvV;
        else
          KvV = "q8_0";
        if (FlashOptions.Contains(ms.Flash))
          Flash = ms.Flash;
        else
          Flash = "auto";

        // Способ загрузки / ленивое чтение (D1, по-модельно, Q4). "" в профиле = не задано
        // (нейтральный дефолт): не обнуляем текущее VM-значение — инвариант CONTEXT §5.3.
        if (!string.IsNullOrEmpty(ms.LoadMode))
          LoadMode = ms.LoadMode;
        if (!string.IsNullOrEmpty(ms.LazyMode))
          LazyMode = ms.LazyMode;

        ManualNglMax = Math.Max(1, g.BlockCount + 8);
        if (ManualNgl > ManualNglMax)
          ManualNgl = ManualNglMax; // хранимое значение клампим, но не сбрасываем

        MtpAvailable = g.HasMtp;
        MtpChecked = MtpAvailable && ms.MtpChecked;

        // Внешние MTP-головы, привязанные к этой модели (шаг 1). Список кандидатов для выбора в UI.
        _externalMtpHeadCandidates = m.ExternalMtpHeads.Count > 0
          ? m.ExternalMtpHeads.Select(h => h.Path).ToList()
          : Array.Empty<string>();
        OnPropertyChanged(nameof(HasExternalMtpHead));
        OnPropertyChanged(nameof(IsMtpSectionVisible));

        DraftMax = Math.Clamp(ms.DraftMax, 1, 16);
        DraftMin = Math.Clamp(ms.DraftMin, 0, DraftMax);
        DraftP = Math.Clamp(ms.DraftP, 0, 1);
        if (KvOptions.Contains(ms.DraftK))
          DraftK = ms.DraftK;
        else
          DraftK = "q8_0";
        if (KvOptions.Contains(ms.DraftV))
          DraftV = ms.DraftV;
        else
          DraftV = "q8_0";

        ExternalMtpHeadPath = string.IsNullOrWhiteSpace(ms.ExternalMtpHeadPath)
          ? null
          : ms.ExternalMtpHeadPath!.Trim();

        // Совместимо с HasReasoning, но читаем из ReasoningCapabilities (S9).
        ReasoningAvailable = g.Reasoning.SupportsReasoning.State == CapabilityState.Yes;

        // Способности preserve/effort — мапим из профиля модели (дефолты нейтральны: Default / "").
        _reasoningPreserve = ms.ReasoningPreserve;
        // D2: выгрузка хост-тензоров на GPU — tri-state по-модельно из профиля модели.
        _opOffload = ms.OpOffload;

        // D3: кэш MoE-экспертов в CPU — по-модельно из профиля модели (нейтральные дефолты).
        _moeCacheMiB = ms.MoeCacheMiB;
        _cpuMoe = ms.CpuMoe;
        _ncpuMoe = ms.NCpuMoe;
        // UI-координация комбо «эксперты в CPU» — через backing-поле (без SaveSoon при загрузке).
        _moeCoeMode = ms.NCpuMoe is { } && ms.CpuMoe ? 2 : ms.CpuMoe ? 1 : 0;
        _isMoeFirstNEnabled = _moeCoeMode == 2;
        _reasoningEffort = string.IsNullOrWhiteSpace(ms.ReasoningEffort) ? "" : ms.ReasoningEffort;

        // D4: RoPE / YaRN — по-модельно из профиля модели (нейтральные дефолты: "" / null / 0).
        _ropeScaling = ms.RopeScaling ?? "";
        _ropeScale = ms.RopeScale;
        _ropeScaleText = RopeScaleToText(ms.RopeScale);
        _yarnOrigCtx = ms.YarnOrigCtx;
        // Продвинутые: null в профиле — дефолт UI -1 (поле показывает «-1»).
        _yarnExtFactor = ms.YarnExtFactor ?? -1;
        _yarnAttnFactor = ms.YarnAttnFactor ?? -1;
        _yarnBetaSlow = ms.YarnBetaSlow ?? -1;
        _yarnBetaFast = ms.YarnBetaFast ?? -1;

        ReasoningMode = ReasoningModeOptions.Contains(ms.ReasoningMode)
          ? ms.ReasoningMode
          : AppDefaults.DefaultReasoningMode;
        ReasonBudget = Math.Clamp(ms.ReasonBudget, 0, 1_000_000);
        _suppressReasonMsgEdit = true;
        ReasonBudgetMessage = string.IsNullOrWhiteSpace(ms.ReasonBudgetMessage)
          ? AppDefaults.DefaultReasonBudgetMessage
          : ms.ReasonBudgetMessage;
        _suppressReasonMsgEdit = false;

        // F6: по-модельные серверные параметры — читаем из профиля модели, переопределяя
        // глобальные дефолты (полученные в ApplyGlobalFromStore()). Неофолтное значение
        // (null / TriStateFlag.Default) не обнуляет VM-свойство: сохраняем текущее (без
        // «молчаливого» сброса). Невозобновляемые скаляры (Mode, Batch, UBatch, Slots, Threads,
        // sampling) профиль несёт всегда — читаем без условия.
        ContextMode = ms.Mode;
        if (ms.PerSlotContextLimit.HasValue)
          PerSlotContextLimit = ms.PerSlotContextLimit.Value;
        if (ms.KvOffload != TriStateFlag.Default)
          KvOffload = ms.KvOffload;
        if (ms.CacheRamMiB.HasValue)
          CacheRam = ms.CacheRamMiB.Value;
        if (ms.CacheIdleSlots != TriStateFlag.Default)
          CacheIdleSlots = ms.CacheIdleSlots;
        Batch = ms.Batch;
        UBatch = ms.UBatch;
        Slots = ms.Slots;
        Threads = ms.Threads;
        SamplingEnabled = ms.SamplingEnabled;
        Temp = ms.Temp;
        TopK = ms.TopK;
        TopP = ms.TopP;
        MinP = ms.MinP;
        RepeatPenalty = ms.RepeatPenalty;
        RepeatLastN = ms.RepeatLastN;
        PresencePenalty = ms.PresencePenalty;
        FrequencyPenalty = ms.FrequencyPenalty;
        Seed = ms.Seed;

        // --jinja: авто по вердикту сканера; ручной выбор юзера имеет приоритет
        _suppressJinjaEdit = true;
        JinjaChecked = ms.JinjaEdited ? ms.UseJinja : g.ToolSupport == ToolSupportKind.Yes;
        _suppressJinjaEdit = false;

        // Строка --jinja видна, только если в GGUF вообще есть chat-шаблон
        JinjaAvailable = g.HasChatTemplate;

        // Подробный вердикт по инструментам уводим во всплывашку, в строке — только да/нет/?
        InfoTools = g.ToolSupport switch
        {
          ToolSupportKind.Yes => "да",
          ToolSupportKind.No => "нет",
          _ => "?"
        };
        InfoToolsFull = g.ToolSupport switch
        {
          ToolSupportKind.Yes => "да — " + g.ToolEvidence,
          ToolSupportKind.No => "нет — " + g.ToolEvidence,
          _ => "неизвестно — " + g.ToolEvidence
        };
        InfoToolsTooltip = InfoToolsFull + "\n\n" + ToolTips.ToolsDetect;

        BuildMmprojList(m, ms);

        // Алиас: не приводим к нижнему регистру; правленный вручную не перегенерируем
        _suppressAliasEdit = true;
        AliasText = (ms.AliasEdited && !string.IsNullOrWhiteSpace(ms.Alias))
          ? ms.Alias
          : AliasBuilder.MakeAlias(m.FileName);
        _suppressAliasEdit = false;

        ApplyInfoSection(g, m.FileName);
      }
      finally
      {
        _suppressSave = false;
      }
    }

    // ==================== Инфо-строки модели (S6) ====================

    /// <summary>
    /// Заполняет инфо-строки правой панели: архитектура, блоки, контекст, размер, MTP,
    /// мультимодальность, рассуждения, имя файла, квантование модели и статус шардов.
    /// Выделяет отдельным методом, чтобы тесты могли подставить GGUF через _gguf/_currentPath
    /// и проверить вывод без парсинга реального файла.
    /// </summary>
    private void ApplyInfoSection(GgufInfo g, string fileName)
    {
      InfoArch = g.Arch;
      InfoBlocks = g.BlockCount.ToString();
      InfoMaxCtx = g.ContextLength.ToString();
      InfoFileSize = $"{g.FileSize / GiB:F2} GiB";
      InfoMtp = FormatInfoMtp(g);
      InfoMultimodal = MmprojAvailable ? "да" : "нет";
      InfoReasoning = g.HasReasoning ? "да" : "нет";
      InfoRope = FormatInfoRope(g);

      ApplyReasoningInfo(g);

      InfoFileName = fileName;
      ApplyQuantizationInfo(g, fileName);
      ApplyShardInfo(g);
      ApplyUnaccountedInfo(g);
    }

    // ==================== Способности reasoning/preserve/effort (S9) ======

    /// <summary>Вывести tri-state вердикты способностей из ReasoningCapabilities в инфо-строки.</summary>
    private void ApplyReasoningInfo(GgufInfo g)
    {
      var caps = g.Reasoning;
      _reasoningState = caps.SupportsReasoning.State;
      _preserveState = caps.SupportsPreserveReasoning.State;
      _effortState = caps.SupportsReasoningEffort.State;
      _supportedEfforts = caps.SupportedEfforts;

      InfoReasoning = FormatVerdict(_reasoningState);
      InfoPreserving = FormatVerdict(_preserveState);
      // Effort: «список: a, b» (известен список), «не определён» (supported, но список неясен),
      // «нет» / «?» иначе. Unknown ≠ нет (С9): список не равен отсутствию поддержки.
      InfoEffort = _effortState == CapabilityState.Yes && _supportedEfforts.Count > 0
        ? "список: " + string.Join(", ", _supportedEfforts)
        : _effortState == CapabilityState.Yes
          ? "не определён"
          : FormatVerdict(_effortState);

      InfoReasoningTooltip = FormatEvidence(caps.SupportsReasoning, ToolTips.ReasoningDetect);
      InfoPreservingTooltip = FormatEvidence(caps.SupportsPreserveReasoning, ToolTips.PreserveDetect);
      InfoEffortTooltip = FormatEvidence(caps.SupportsReasoningEffort, ToolTips.EffortDetect);
    }

    private static string FormatVerdict(CapabilityState state) => state switch
    {
      CapabilityState.Yes => "да",
      CapabilityState.No => "нет",
      _ => "?"
    };

    /// <summary>
    /// Тултип с доказательствами: вердикт, уверенность, маркеры (или честный «шаблон не распознан»)
    /// и ссылка на help. Не пусто при любом вердикте — С9 (§5.7), Unknown != нет.
    /// </summary>
    private static string FormatEvidence(CapabilityVerdict v, string helpNote)
    {
      var sb = new System.Text.StringBuilder();
      sb.Append(stateName(v.State)).Append(" (уверенность: ").Append(v.Confidence).Append(")");
      if (v.Evidence.Count > 0)
      {
        sb.Append("\nМаркеры:\n").Append(string.Join("\n", v.Evidence.Select(e => "• " + e.Marker + " — " + e.Location)));
      }
      else
      {
        sb.Append("\nШаблон не распознан— сервер подберёт поведение по семейству.");
      }
      sb.Append("\n\n").Append(helpNote);
      return sb.ToString();
    }

    private static string stateName(CapabilityState state) => state switch
    {
      CapabilityState.Yes => "да",
      CapabilityState.No => "нет",
      _ => "неизвестно"
    };

    /// <summary>
    /// Хук для регрессионных тестов (S6): подставляет GGUF через _gguf/_currentPath и переcomputes
    /// инфо-строки, чтобы проверить вывод VM без парсинга реального GGUF-файла.
    /// </summary>
    internal void RefreshModelInfoForTest(GgufInfo g, string fileName)
    {
      _gguf = g;
      _currentPath = "Models/" + fileName;
      ApplyInfoSection(g, fileName);
    }

    /// <summary>Квантование модели из Core (S5): метка в строку, детали — в тултип (S6).</summary>
    private void ApplyQuantizationInfo(GgufInfo g, string fileName)
    {
      var q = QuantizationAnalyzer.Analyze(g, fileName);

      InfoQuantization = q.Label;

      var notes = new System.Text.StringBuilder(ToolTips.QuantizationRow);
      notes.Append("\n\n");
      notes.Append(SourceLabel(q.Source));
      if (q.Source != QuantizationSource.NoData)
        notes.Append(": bpw ").Append(q.Bpw.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
      notes.Append('\n');

      // Распределение типов с долями (топ-4 по байтам).
      if (q.TypeShares.Count > 0)
      {
        notes.Append("распределение типов: ");
        notes.Append(string.Join(", ", q.TypeShares.Select(s =>
          $"{s.TypeName} {s.Share * 100:F1}%")));
        notes.Append('\n');
      }

      // Все заметки из Core.
      foreach (var n in q.Notes)
        notes.Append(n).Append('\n');

      InfoQuantizationTooltip = notes.ToString();
    }

    private static string SourceLabel(QuantizationSource source) => source switch
    {
      QuantizationSource.Metadata => "из GGUF (general.file_type)",
      QuantizationSource.Guessed => "оценка по весам (body-тензоры)",
      _ => "нет данных",
    };

    /// <summary>Строка «Файлы шарда»: одиночная модель / набор / предупреждение о нехватке (S6).
    /// Статус набора — из GGUF (SplitStatus/SplitCount/MissingShardPaths), UI только форматирует.
    /// </summary>
    private void ApplyShardInfo(GgufInfo g)
    {
      InfoShards = g.SplitStatus == SplitStatus.NotApplicable ? "1 файл" : PluralFiles(g.SplitCount, "файлов");

      var missing = g.MissingShardPaths;
      InfoShardWarning = missing.Count > 0
        ? "⚠ не хватает шардов: " + string.Join(", ", missing)
        : "";
    }

    private static string PluralFiles(int n, string genitive) => n switch
    {
      1 => $"{n} файл",
      >= 2 and <= 4 => $"{n} {genitive} (shards)",
      _ => $"{n} {genitive} (shards)",
    };

    /// <summary>«Учтено N GiB» из UnknownBytes — только если байты реально есть (S6, Q5).</summary>
    private void ApplyUnaccountedInfo(GgufInfo g)
    {
      InfoUnaccounted = g.UnknownBytes > 0 ? $"не учтено {g.UnknownBytes / GiB:F2} GiB" : "";
    }

    // D5: инфо-строка «что заявлено в GGUF» для RoPE/YaRN. Формат:
    // «RoPE: scaling=<тип|нет в GGUF (→linear)>, orig_ctx=<ctx>, freq_base=<f>».
    // Дефолты сервера (llama.cpp): тип linear, freq_base 1e7, orig_ctx = context_length.
    private static string FormatInfoRope(GgufInfo g)
    {
      var sb = new System.Text.StringBuilder();
      sb.Append("RoPE: scaling=").Append(g.RopeScalingType ?? "нет в GGUF (→linear)").Append(", ");
      sb.Append("orig_ctx=").Append(g.RopeOrigCtx ?? g.ContextLength).Append(", ");
      sb.Append("freq_base=").Append(FormatRopeFreqBase(g.RopeFreqBase));
      return sb.ToString();
    }

    // Дефолт llama.cpp — freq_base 1e7. m-9: различаем «нет в GGUF» (v≈0) и «явно равно дефолту»
    // (v≈1e7) — сравнение double с допуском, иначе `1e7` и `0` смешивались бы в одно и то же «1e7».
    private static string FormatRopeFreqBase(double v)
    {
      const double Default = 1e7;
      const double AbsentTolerance = 1e-6;        // v≈0 → ключ absent
      const double DefaultTolerance = Default * 1e-6; // ±10 на 1e7 (float32→double шум)
      if (Math.Abs(v) <= AbsentTolerance)
        return "нет в GGUF (→1e7)"; // ключ absent → серверный дефолт 1e7
      if (Math.Abs(v - Default) <= DefaultTolerance)
        return "1e7";               // явно равно дефолту llama.cpp
      return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Строка MTP в инфо: да/нет + тип и число доп. токенов, если удалось распознать.
    private static string FormatInfoMtp(GgufInfo g)
    {
      if (!g.HasMtp)
        return "нет";
      string size = $"~{g.MtpSize / MiB:F0} MiB";
      if (g.MtpKind.Length == 0)
        return $"да, {size}";
      string kind = g.MtpKind == "extra" ? "доп. блоки" : g.MtpKind;   // nextn | mtp
      return g.MtpTokens > 0
        ? $"да — {kind}, +{g.MtpTokens} {TokensWord(g.MtpTokens)} за шаг, {size}"
        : $"да — {kind}, {size}";
    }

    private static string TokensWord(int n)
    {
      int d10 = n % 10, d100 = n % 100;
      if (d10 == 1 && d100 != 11) return "токен";
      if (d10 is >= 2 and <= 4 && (d100 < 10 || d100 >= 20)) return "токена";
      return "токенов";
    }

    // ==================== Мультимодальность ====================

    public ObservableCollection<MmprojEntry> MmprojFiles { get; } = new();

    private bool _mmprojAvailable;
    public bool MmprojAvailable { get => _mmprojAvailable; private set => Set(ref _mmprojAvailable, value); }

    private MmprojEntry? _selectedMmproj;
    public MmprojEntry? SelectedMmproj
    {
      get => _selectedMmproj;
      set { if (Set(ref _selectedMmproj, value)) { UpdateMmprojInfo(); SaveSoon(); } }
    }

    private bool _mmprojChecked;
    public bool MmprojChecked
    {
      get => _mmprojChecked;
      set { if (Set(ref _mmprojChecked, value)) SaveSoon(); }
    }

    private string _mmprojInfoText = "";
    public string MmprojInfoText { get => _mmprojInfoText; private set => Set(ref _mmprojInfoText, value); }

    private void BuildMmprojList(ModelEntry m, ModelSettings ms)
    {
      MmprojFiles.Clear();

      // mmproj-файлы ищем только в той же папке, где лежит модель
      foreach (var p in m.LocalMmproj)
      {
        long size = 0;
        try
        { size = new FileInfo(p).Length; }
        catch { }
        MmprojFiles.Add(new MmprojEntry { FullPath = p, DisplayName = Path.GetFileName(p), FileSize = size });
      }

      MmprojAvailable = MmprojFiles.Count > 0;

      var chosen = MmprojFiles.FirstOrDefault(f => f.FullPath.Equals(ms.MmprojPath, StringComparison.OrdinalIgnoreCase))
             ?? MmprojFiles.FirstOrDefault();
      SelectedMmproj = chosen;
      MmprojChecked = MmprojAvailable && ms.MmprojEnabled && chosen != null;

      UpdateMmprojInfo();
    }

    private void UpdateMmprojInfo()
    {
      if (SelectedMmproj == null)
      {
        MmprojInfoText = "mmproj-файлы не найдены";
        return;
      }
      double mib = SelectedMmproj.FileSize / (1024.0 * 1024.0);
      MmprojInfoText = $"Проектор: {Path.GetFileName(SelectedMmproj.FullPath)} (~{mib:F0} MiB)";
    }
  }
}
