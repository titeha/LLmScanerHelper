using System.Collections.ObjectModel;
using System.Windows.Input;

using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Kv;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.Texts;
using LlmScanHelper.UI.Services;
using MvvmUtilites;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Главный MVVM-вьюмодель: состояние панели, сканирование,
  /// сохранение параметров (JSON рядом с exe + по-модельные профили).
  /// Разбивка по файлам:
  ///   MainViewModel.Model.cs        — инфо о модели, загрузка, мультимодальность (mmproj);
  ///   MainViewModel.MtpReasoning.cs — сервер (хост/порт), MTP, reasoning, jinja;
  ///   MainViewModel.Gpu.cs          — GPU layout и опрос устройств;
  ///   MainViewModel.Presets.cs      — пресеты;
  ///   MainViewModel.Catalogs.cs     — корневые каталоги моделей;
  ///   MainViewModel.Persistence.cs  — сохранение/загрузка настроек;
  ///   MainViewModel.Output.cs       — сборка команды, предупреждения, оценка слоёв.
  /// </summary>
  public sealed partial class MainViewModel : ObservableObject
  {
    // Not readonly — internal test hook UseSettingsStoreForTest swaps in a store backed by a
    // temp settings file (VM-level roundtrip without touching settings.json next to the exe).
    private SettingsStore _store = new();
    internal GgufInfo? _gguf;              // internal — для регрессионных тестов
    private List<GpuDeviceInfo> _gpus = new();
    internal string? _currentPath;         // путь текущей модели (ключ по-модельного профиля); internal — для тестов
    private bool _suppressSave;            // массовое применение — без сохранения
    private bool _suppressAliasEdit;       // программная установка алиаса
    private int _loadSeq;                  // защита от гонок при быстрой смене моделей
    private readonly IClipboard _clipboard;
    private readonly IUiWindows _uiWindows;
    private readonly IFolderPicker _folderPicker;

    public MainViewModel(IClipboard clipboard, IUiWindows uiWindows, IFolderPicker folderPicker)
    {
      _clipboard = clipboard;
      _uiWindows = uiWindows;
      _folderPicker = folderPicker;

      // Debouncer — в конструкторе, потому что иннициализатор поля не может обращаться к this
      // (SaveNow и CopyStatusText — экземпляры).
      _saveDebouncer = new Debouncer(800, SaveNow);
      _flashDebouncer = new Debouncer(1500, () => CopyStatusText = "");

      _store.Load();
      ApplyGlobalFromStore();
      ApplyCatalogsFromStore();

      ScanCommand = new AsyncRelayCommand(ScanAsync);
      RefreshGpusCommand = new AsyncRelayCommand(RefreshGpusAsync);
      BuildCommandCommand = new RelayCommand(BuildOutputs);
      CopyCommandCommand = new RelayCommand(CopyToClipboard);
      CopyAliasCommand = new RelayCommand(CopyAliasToClipboard);

      PresetComputeOnlyCommand = new RelayCommand(() => ApplyBaseAuto(AppDefaults.SafeReserveDesktopGiB, PresetDevices.ComputeOnly));
      PresetDesktopOnlyCommand = new RelayCommand(ApplyPresetDesktopOnly);
      PresetSafeCommand = new RelayCommand(() => ApplyBaseAuto(AppDefaults.SafeReserveDesktopGiB, PresetDevices.Combined));
      PresetBalancedCommand = new RelayCommand(() => ApplyBaseAuto(AppDefaults.BalancedReserveDesktopGiB, PresetDevices.Combined));
      PresetAggressiveCommand = new RelayCommand(() => ApplyBaseAuto(AppDefaults.AggressiveReserveDesktopGiB, PresetDevices.Combined));
      PresetQ8Command = new RelayCommand(ApplyPresetQ8);
      PresetComputeTuningCommand = new RelayCommand(ApplyPresetComputeTuning);

      AddCatalogCommand = new AsyncRelayCommand(AddCatalogAsync);
      RemoveCatalogCommand = new RelayCommand(RemoveCatalog);
      EditCatalogCommand = new AsyncRelayCommand(EditCatalogAsync);

      ReasonBudgetMessagesEditorCommand = new RelayCommand(OpenReasonBudgetMessagesEditor);

      OpenSettingsCommand = new RelayCommand(OpenSettings);
      OpenHelpCommand = new RelayCommand(OpenHelp);
    }

    /// <summary>Открывает модальное окно настроек (блокирует главное до закрытия).</summary>
    private void OpenSettings()
    {
      _uiWindows.OpenSettings(this);
    }

    /// <summary>Открывает модальное окно справки «Почему так» (блокирует главное до закрытия).</summary>
    private void OpenHelp()
    {
      _uiWindows.OpenHelp(this);
    }

    /// <summary>Открывает окно редактирования сообщений бюджета reasoning.</summary>
    private void OpenReasonBudgetMessagesEditor()
    {
      _uiWindows.OpenReasonBudgetMessagesEditor(this);
    }

    /// <summary>Вызывается из MainWindow после загрузки окна.</summary>
    public async Task InitializeAsync()
    {
      await ScanAsync();
      // GPU НЕ опрашиваем автоматически (как в LINQPad-версии) — кнопка «Обновить GPU».
    }

    /// <summary>
    /// Внутренний тестовый хук (S9): подставлять хранилище настроек с заданным файлом и перезагрузить
    /// глобальные параметры из него. Позволяет прогнать roundtrip save → load на временном файле,
    /// без обращения к реальному settings.json рядом с exe и без утечки состояния между тестами.
    /// </summary>
    internal void UseSettingsStoreForTest(SettingsStore store)
    {
      _store = store;
      _suppressSave = true;
      try
      {
        ApplyGlobalFromStore();
      }
      finally
      {
        _suppressSave = false;
      }
    }

    // ==================== Модели ====================

    public ObservableCollection<ModelEntry> Models { get; } = new();

    private ModelEntry? _selectedModel;
    public ModelEntry? SelectedModel
    {
      get => _selectedModel;
      set
      {
        if (ReferenceEquals(_selectedModel, value))
          return;
        FlushPendingSave();           // правки старой модели — в её профиль
        if (!Set(ref _selectedModel, value))
          return;
        _ = LoadModelAsync(value);
      }
    }

    // Подсказка для комбокса моделей (общая для всех моделей; отдельного draft-маркера нет —
    // standalone draft-файлы с E4 живут во внешних MTP-головах, а не в каталоге моделей).
    public string ModelComboTooltip => ToolTips.ModelCombo;

    private string _statusText = "Модель не загружена";
    public string StatusText
    {
      get => _statusText;
      set => Set(ref _statusText, value);
    }

    // Допустимые типы KV-кэша из help llama-server (9 значений, тот же порядок). Источник —
    // Core (KvCacheTypes.Allowed): один каталог на всю программу, без второго списка в VM.
    public string[] KvOptions { get; } = KvCacheTypes.Allowed.ToArray();
    public string[] FlashOptions { get; } = { "auto", "on", "off" };
    // ТЗ2: режим рассуждений (значения совпадают с флагом --reasoning).
    public string[] ReasoningModeOptions { get; } = { "auto", "on", "off" };
    public string[] ModeOptions { get; } = { "AUTO — llama.cpp --fit", "MANUAL — экспертный" };
    public string[] SplitModeOptions { get; } = { "layer", "row", "tensor", "none" };

    // D4: маскируемый список preset'ов для редактируемого комбо «масштаб RoPE» (по умолчанию → null).
    public string[] RopeScaleOptions { get; } = { "по умолчанию", "1.0", "1.5", "2.0", "3.0", "4.0" };

    // ==================== Контекст / KV / Attention ====================

    private int _maxContext = 131072;
    public int MaxContext
    {
      get => _maxContext;
      private set { if (Set(ref _maxContext, value)) { OnPropertyChanged(nameof(ContextTick)); OnPropertyChanged(nameof(ContextLarge)); } }
    }

    public int ContextTick => Math.Max(4096, MaxContext / 30);
    public int ContextLarge => Math.Max(4096, MaxContext / 10);

    private int _context = AppDefaults.DefaultContext;
    public int Context
    {
      get => _context;
      set { value = Math.Clamp(value, 1024, MaxContext); if (Set(ref _context, value)) SaveSoon(); }
    }

    private string _kvK = "q8_0";
    public string KvK { get => _kvK; set { if (Set(ref _kvK, value)) SaveSoon(); } }

    private string _kvV = "q8_0";
    public string KvV { get => _kvV; set { if (Set(ref _kvV, value)) SaveSoon(); } }

    private string _flash = "auto";
    public string Flash { get => _flash; set { if (Set(ref _flash, value)) SaveSoon(); } }

    // Способ загрузки весов / ленивое чтение (D1, по-модельно, Q4). "" = не эмитировать.
    private string _loadMode = "";
    public string LoadMode
    {
      get => _loadMode;
      set { if (Set(ref _loadMode, value)) SaveSoon(); }
    }

    private string _lazyMode = "";
    public string LazyMode
    {
      get => _lazyMode;
      set { if (Set(ref _lazyMode, value)) SaveSoon(); }
    }

    // ==================== Контекст: режим, слоты, unified KV, кэш (S9) ======
    // Эти свойства мапятся в Core-record ContextConfig (один к одному) в BuildContextConfig().
    // Режим задания контекста — enum из Core (единый источник); подписи — в массивах ниже,
    // порядок совпадает с Order enum ContextMode { TotalPool, PerSlotLimit, ModelDefault }.
    private ContextMode _contextMode = ContextMode.TotalPool;
    public ContextMode ContextMode
    {
      get => _contextMode;
      set
      {
        if (Set(ref _contextMode, value))
        {
          UpdateContextPoolLabel();                 // вычисляемый пул пересчитывается при смене режима
          // B2: блокировка контролов и подпись режима зависят от режима — оповестим UI.
          OnPropertyChanged(nameof(IsPerSlotLimitMode));
          OnPropertyChanged(nameof(IsTotalPoolMode));
          OnPropertyChanged(nameof(PerSlotModeHint));
          SaveSoon();
        }
      }
    }

    /// <summary>Персот-контролы («лимит на slot») активны только в режиме лимита на слот.
    /// Используется в UI для IsEnabled TextBox и Slider (B2, приёмка §1). Свойство вычисляемое.</summary>
    public bool IsPerSlotLimitMode => _contextMode == ContextMode.PerSlotLimit;

    /// <summary>Поле «общий контекст (-c)» активно только в режиме общего пула.
    /// Привязка IsEnabled TextBox/Slider в PanelTabView (B2, приёмка §1). Свойство вычисляемое,
    /// чтобы не зависеть кругового пути SelectedIndex/SelectedValue комбо-бокса (баг ctx-textbox).
    /// </summary>
    public bool IsTotalPoolMode => _contextMode == ContextMode.TotalPool;

    /// <summary>Подпись режима рядом с «лимит на слот», когда контролы заблокированы (B2, приёмка §2).
    /// В PerSlotLimit — пусто (контролы активны). Текст — в task.md §1.3.</summary>
    public string PerSlotModeHint
    {
      get => _contextMode switch
      {
        ContextMode.TotalPool => "лимит на слот не используется",
        ContextMode.ModelDefault => "-c и лимит не передаются",
        _ => "",
      };
    }

    /// <summary>Лимит контекста на один слот (--kv-unified-per-slot). 0 = не задавать.</summary>
    private int _perSlotContextLimit;
    public int PerSlotContextLimit
    {
      get => _perSlotContextLimit;
      set { value = Math.Max(0, value); if (Set(ref _perSlotContextLimit, value)) { UpdateContextPoolLabel(); SaveSoon(); } }
    }

    /// <summary>Единый KV-буфер: по умолчанию флаг не эмитируется (сервер берёт свой дефолт).</summary>
    private TriStateFlag _unifiedKv = TriStateFlag.Default;
    public TriStateFlag UnifiedKv
    {
      get => _unifiedKv;
      set { if (Set(ref _unifiedKv, value)) SaveSoon(); }
    }

    /// <summary>RAM-backed кэш в MiB (--cache-ram). 0 = дефолт сервера 8192.</summary>
    private int _cacheRam = 0;
    public int CacheRam
    {
      get => _cacheRam;
      set { value = Math.Max(0, value); if (Set(ref _cacheRam, value)) SaveSoon(); }
    }

    /// <summary>Сохранять idle-слоты в prompt cache (tri-state: Default/On/Off).</summary>
    private TriStateFlag _cacheIdleSlots = TriStateFlag.Default;
    public TriStateFlag CacheIdleSlots
    {
      get => _cacheIdleSlots;
      set { if (Set(ref _cacheIdleSlots, value)) SaveSoon(); }
    }

    /// <summary>Выгрузка KV-кэша на CPU (tri-state: Default/On/Off).</summary>
    private TriStateFlag _kvOffload = TriStateFlag.Default;
    public TriStateFlag KvOffload
    {
      get => _kvOffload;
      set { if (Set(ref _kvOffload, value)) SaveSoon(); }
    }

    /// <summary>Максимум контекстных чекпоинтов на слот (--ctx-checkpoints). 0 = не задавать.</summary>
    private int _ctxCheckpoints = 0;
    public int CtxCheckpoints
    {
      get => _ctxCheckpoints;
      set { value = Math.Max(0, value); if (Set(ref _ctxCheckpoints, value)) SaveSoon(); }
    }

    /// <summary>Минимальный шаг между чекпоинтами в токенах (--checkpoint-min-step). 0 = не задавать.</summary>
    private int _checkpointMinStep = 0;
    public int CheckpointMinStep
    {
      get => _checkpointMinStep;
      set { value = Math.Max(0, value); if (Set(ref _checkpointMinStep, value)) SaveSoon(); }
    }

    /// <summary>Подписи режима контекста в порядке enum ContextMode (для ComboBox).</summary>
    public IReadOnlyList<string> ContextModeLabels { get; } =
      new[] { "Общий пул (-c)", "Лимит на слот (--kv-unified-per-slot)", "По умолчанию модели" };

    /// <summary>Подписи tri-state в порядке enum TriStateFlag (Default, On, Off).</summary>
    public IReadOnlyList<string> TriStateLabels { get; } =
      new[] { "По умолчанию", "Включить", "Выключить" };

    private string _computedPoolText = "";
    /// <summary>Текст вычисляемого общего пула в per-slot режиме: «2 × 32768 = 65536». Пусто, если пул не вычисляется.</summary>
    public string ComputedTotalContextText
    {
      get => _computedPoolText;
      private set => Set(ref _computedPoolText, value);
    }

    /// <summary>Пересчитывать подпись вычисляемого пула: при смене режима / слотов / лимита на слот.</summary>
    private void UpdateContextPoolLabel()
    {
      int? perSlot = _perSlotContextLimit > 0 ? (int?)_perSlotContextLimit : null;
      if (_contextMode == ContextMode.PerSlotLimit && perSlot is { } l)
      {
        if (_slots > 0)
          ComputedTotalContextText = $"{_slots} × {l} = {(long)_slots * l}";   // «2 × 32768 = 65536»
        else
          ComputedTotalContextText = $"4 × {l}";   // auto-слоты: сервер считает 4 × N
      }
      else
        ComputedTotalContextText = "";
    }

    /// <summary>Собрать Core-record ContextConfig из свойств VM (один к одному, без логики). S9.</summary>
    private ContextConfig BuildContextConfig()
    {
      int? totalCtx = _contextMode == ContextMode.TotalPool ? (int?)_context : null;  // -c только в TotalPool
      // B1: лимит на слот эмитится только в PerSlotLimit; в других режимах — не передаём в команду,
      // но само свойство _perSlotContextLimit не обнуляем (переключение режима восстанавливает ввод).
      int? perSlot = _contextMode == ContextMode.PerSlotLimit && _perSlotContextLimit > 0
        ? (int?)_perSlotContextLimit : null;
      int? cacheRam = _cacheRam > 0 ? (int?)_cacheRam : null;
      int? ctxCk = _ctxCheckpoints > 0 ? (int?)_ctxCheckpoints : null;
      int? ckStep = _checkpointMinStep > 0 ? (int?)_checkpointMinStep : null;
      return new ContextConfig
      {
        Slots = _slots > 0 ? (int?)_slots : null,
        Mode = _contextMode,
        UnifiedKv = _unifiedKv,
        TotalContext = totalCtx,   // TotalPool → -c; PerSlotLimit/ModelDefault → не эмитировать
        PerSlotContextLimit = perSlot,
        CacheRam = cacheRam,
        CacheIdleSlots = _cacheIdleSlots,
        KvOffload = _kvOffload,
        CtxCheckpoints = ctxCk,
        CheckpointMinStep = ckStep,
      };
    }

    // ==================== Производительность / агент ====================

    private int _batch = AppDefaults.DefaultBatch;
    public int Batch { get => _batch; set { if (Set(ref _batch, value)) SaveSoon(); } }

    private int _ubatch = AppDefaults.DefaultUBatch;
    public int UBatch { get => _ubatch; set { if (Set(ref _ubatch, value)) SaveSoon(); } }

    private int _slots = AppDefaults.DefaultSlots;
    public int Slots
    {
      get => _slots;
      set { if (Set(ref _slots, value)) { UpdateContextPoolLabel(); SaveSoon(); } }
    }

    private int _threads = 0;
    public int Threads { get => _threads; set { if (Set(ref _threads, value)) SaveSoon(); } }

    private int _threadsBatch = 0;
    public int ThreadsBatch { get => _threadsBatch; set { if (Set(ref _threadsBatch, value)) SaveSoon(); } }

    private int _cpuMaskBatch = 0;
    public int CpuMaskBatch { get => _cpuMaskBatch; set { if (Set(ref _cpuMaskBatch, value)) SaveSoon(); } }

    private int _cpuStrictBatch = 0;
    public int CpuStrictBatch { get => _cpuStrictBatch; set { if (Set(ref _cpuStrictBatch, value)) SaveSoon(); } }

    private bool _promptCache = true;
    public bool PromptCache { get => _promptCache; set { if (Set(ref _promptCache, value)) SaveSoon(); } }

    private int _cacheReuse = AppDefaults.DefaultCacheReuse;
    public int CacheReuse { get => _cacheReuse; set { if (Set(ref _cacheReuse, value)) SaveSoon(); } }

    private int _ssePing = AppDefaults.DefaultSsePing;
    public int SsePing { get => _ssePing; set { if (Set(ref _ssePing, value)) SaveSoon(); } }

    private int _timeout = AppDefaults.DefaultTimeout;
    public int Timeout { get => _timeout; set { if (Set(ref _timeout, value)) SaveSoon(); } }

    private bool _perf = true;
    public bool Perf { get => _perf; set { if (Set(ref _perf, value)) SaveSoon(); } }

    // ==================== Sampling (параметры разработчика) ====================

    private bool _samplingEnabled = AppDefaults.DefaultSamplingEnabled;
    public bool SamplingEnabled { get => _samplingEnabled; set { if (Set(ref _samplingEnabled, value)) SaveSoon(); } }

    private double _temp = AppDefaults.DefaultTemp;
    public double Temp { get => _temp; set { if (Set(ref _temp, value)) SaveSoon(); } }

    private int _topK = AppDefaults.DefaultTopK;
    public int TopK { get => _topK; set { if (Set(ref _topK, value)) SaveSoon(); } }

    private double _topP = AppDefaults.DefaultTopP;
    public double TopP { get => _topP; set { if (Set(ref _topP, value)) SaveSoon(); } }

    private double _minP = AppDefaults.DefaultMinP;
    public double MinP { get => _minP; set { if (Set(ref _minP, value)) SaveSoon(); } }

    private double _repeatPenalty = AppDefaults.DefaultRepeatPenalty;
    public double RepeatPenalty { get => _repeatPenalty; set { if (Set(ref _repeatPenalty, value)) SaveSoon(); } }

    private int _repeatLastN = AppDefaults.DefaultRepeatLastN;
    public int RepeatLastN { get => _repeatLastN; set { if (Set(ref _repeatLastN, value)) SaveSoon(); } }

    private double _presencePenalty = AppDefaults.DefaultPresencePenalty;
    public double PresencePenalty { get => _presencePenalty; set { if (Set(ref _presencePenalty, value)) SaveSoon(); } }

    private double _frequencyPenalty = AppDefaults.DefaultFrequencyPenalty;
    public double FrequencyPenalty { get => _frequencyPenalty; set { if (Set(ref _frequencyPenalty, value)) SaveSoon(); } }

    private int _seed = AppDefaults.DefaultSeed;
    public int Seed { get => _seed; set { if (Set(ref _seed, value)) SaveSoon(); } }

    // ==================== Выходы ====================

    private string _launchCommand = "(выбери модель и нажми «Собрать команду»)";
    public string LaunchCommand { get => _launchCommand; private set => Set(ref _launchCommand, value); }

    public ObservableCollection<string> Warnings { get; } = new();

    private string _copyStatusText = "";
    public string CopyStatusText { get => _copyStatusText; private set => Set(ref _copyStatusText, value); }

    private string _layerEstimateText = "Оценка: модель не выбрана.";
    public string LayerEstimateText { get => _layerEstimateText; private set => Set(ref _layerEstimateText, value); }

    // ==================== Алиас ====================

    private string _aliasText = AppDefaults.DefaultAlias;
    public string AliasText
    {
      get => _aliasText;
      set
      {
        if (!Set(ref _aliasText, value))
          return;
        if (_suppressAliasEdit)
          return;
        // Ручная правка: фиксируем в профиле модели (регистр сохраняется как ввели)
        if (_currentPath != null)
        {
          var ms = _store.GetOrCreateModel(_currentPath);
          ms.Alias = value;
          ms.AliasEdited = true;
        }
        SaveSoon();
      }
    }

    // ==================== Команды ====================

    public ICommand ScanCommand { get; }
    public ICommand RefreshGpusCommand { get; }
    public ICommand BuildCommandCommand { get; }
    public ICommand CopyCommandCommand { get; }
    public ICommand CopyAliasCommand { get; }
    public ICommand PresetComputeOnlyCommand { get; }
    public ICommand PresetDesktopOnlyCommand { get; }
    public ICommand PresetSafeCommand { get; }
    public ICommand PresetBalancedCommand { get; }
    public ICommand PresetAggressiveCommand { get; }
    public ICommand PresetQ8Command { get; }
    public ICommand PresetComputeTuningCommand { get; }
    public ICommand AddCatalogCommand { get; }
    public ICommand RemoveCatalogCommand { get; }
    public ICommand EditCatalogCommand { get; }
    public ICommand ReasonBudgetMessagesEditorCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenHelpCommand { get; }

    // ==================== Сканирование ====================

    private async Task ScanAsync()
    {
      StatusText = "Сканирование моделей...";
      // Логика «и»: сканируем все каталоги и объединяем найденные модели.
      var res = await Task.Run(() => GgufScannerService.ScanCatalogs(Catalogs));

      if (res.Error != null)
      {
        StatusText = res.Error;
        return;
      }

      Models.Clear();
      foreach (var m in res.Models)
        Models.Add(m);

      if (res.Warnings.Count > 0)
        StatusText = "Сканирование завершено с предупреждениями: " + string.Join("; ", res.Warnings);

      if (Models.Count == 0)
      {
        StatusText = "GGUF не найдены ни в одном каталоге";
        return;
      }

      SelectedModel = Models.FirstOrDefault(x =>
        x.FullPath.Equals(_store.Settings.LastModelPath, StringComparison.OrdinalIgnoreCase)) ?? Models[0]; // триггерит LoadModelAsync
    }

    private const double MiB = 1024.0 * 1024.0;
    private const double GiB = 1024.0 * 1024.0 * 1024.0;
  }
}
