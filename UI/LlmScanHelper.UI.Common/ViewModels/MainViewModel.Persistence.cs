using LlmScanHelper.Models;
using LlmScanHelper.UI.Services;
using LlmScanHelper.Models.Settings;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Частичный класс: сохранение и загрузка параметров (глобальные + по-модельные профили).
  /// </summary>
  public sealed partial class MainViewModel
  {
    // ==================== Сохранение параметров ====================

    // Инициализируется в конструкторе MainViewModel (инициализатор поля не может обращаться к this).
    private readonly Debouncer _saveDebouncer;

    private void SaveSoon()
    {
      if (_suppressSave)
        return;
      _saveDebouncer.Stop();
      _saveDebouncer.Start();
    }

    /// <summary>Немедленно сбросить отложенные правки в хранилище (сохранить сейчас).</summary>
    public void FlushPendingSave()
    {
      _saveDebouncer.Stop();
      if (_suppressSave)
        return;
      if (_currentPath != null || Models.Count > 0)
        SaveNow();
    }

    /// <summary>Синхронное сохранение: глобальные параметры + профиль текущей модели.</summary>
    public void SaveNow()
    {
      var s = _store.Settings;
      s.Catalogs = [.. Catalogs];
      s.SelectedCatalogIndex = Math.Max(0, Catalogs.IndexOf(SelectedCatalog));
      s.LastModelPath = _currentPath ?? "";
      s.Global = SnapshotGlobal();
      s.ReasonBudgetMessages = ReasonBudgetMessages.ToList();

      if (_currentPath != null)
      {
        var ms = _store.GetOrCreateModel(_currentPath);
        FillModelSettings(ms);
      }

      _store.Save(s);
    }

    private void ApplyGlobalFromStore()
    {
      _suppressSave = true;
      try
      {
        var gp = _store.Settings.Global;
        Host = gp.Host;
        Port = Math.Clamp(gp.Port, 1024, 65535);
        DevicesText = gp.Devices;
        // Маппинг имён v4→v5: в GlobalParams резервы переименованы (Compute/Desktop),
        // а свойства VM ещё брендовые (S8). Перенос значений без изменения смысла.
        ReserveComputeGiB = gp.ReserveComputeGiB;
        ReserveDesktopGiB = gp.ReserveDesktopGiB;
        ModeIndex = Math.Clamp(gp.ModeIndex, 0, 1);
        if (SplitModeOptions.Contains(gp.SplitMode))
          SplitMode = gp.SplitMode;
        ManualNgl = Math.Max(0, gp.ManualNgl);
        Split0 = Math.Max(0, gp.Split0);
        Split1 = Math.Max(0, gp.Split1);
        Batch = Math.Max(32, gp.Batch);
        UBatch = Math.Max(8, gp.UBatch);
        Slots = Math.Max(1, gp.Slots);
        Threads = Math.Max(0, gp.Threads);
        ThreadsBatch = Math.Max(0, gp.ThreadsBatch);
        CpuMaskBatch = Math.Max(0, gp.CpuMaskBatch);
        CpuStrictBatch = Math.Max(0, gp.CpuStrictBatch);
        PromptCache = gp.PromptCache;
        CacheReuse = Math.Max(0, gp.CacheReuse);
        SsePing = Math.Clamp(gp.SsePing, 1, 300);
        Timeout = Math.Clamp(gp.Timeout, 60, 86400);
        Perf = gp.Perf;

        // Контекст / KV-кэш (S9): загрузка из GlobalParams. 0/пусто в файле → VM-дефолт.
        ContextMode = gp.Mode;
        UnifiedKv = gp.UnifiedKv;
        PerSlotContextLimit = Math.Max(0, gp.PerSlotContextLimit ?? 0);
        CacheIdleSlots = gp.CacheIdleSlots;
        KvOffload = gp.KvOffload;
        CacheRam = Math.Max(0, gp.CacheRamMiB ?? 0);
        CtxCheckpoints = Math.Max(0, gp.CtxCheckpoints ?? 0);
        CheckpointMinStep = Math.Max(0, gp.CheckpointMinStep ?? 0);

        SamplingEnabled = gp.SamplingEnabled;
        Temp = Math.Clamp(gp.Temp, 0, 2);
        TopK = Math.Clamp(gp.TopK, 0, 200);
        TopP = Math.Clamp(gp.TopP, 0, 1);
        MinP = Math.Clamp(gp.MinP, 0, 1);
        RepeatPenalty = Math.Clamp(gp.RepeatPenalty, 0, 2);
        RepeatLastN = Math.Clamp(gp.RepeatLastN, 0, 8192);
        PresencePenalty = Math.Clamp(gp.PresencePenalty, -2, 2);
        FrequencyPenalty = Math.Clamp(gp.FrequencyPenalty, -2, 2);
        Seed = gp.Seed;

        // ТЗ1: общий список сообщений бюджета; пустой список сидится стандартным текстом,
        // чтобы предзаполненное поле было валидным пунктом ComboBox.
        ReasonBudgetMessages.Clear();
        foreach (var msg in _store.Settings.ReasonBudgetMessages)
          ReasonBudgetMessages.Add(msg);
        if (ReasonBudgetMessages.Count == 0)
          ReasonBudgetMessages.Add(AppDefaults.DefaultReasonBudgetMessage);

      }
      finally { _suppressSave = false; }
    }

    private GlobalParams SnapshotGlobal() => new()
    {
      Host = Host,
      Port = Port,
      Devices = DevicesText,
      // Маппинг имён v4→v5: записываем в новые поля GlobalParams из свойств VM.
      ReserveComputeGiB = ReserveComputeGiB,
      ReserveDesktopGiB = ReserveDesktopGiB,
      ModeIndex = ModeIndex,
      SplitMode = SplitMode,
      ManualNgl = ManualNgl,
      Split0 = Split0,
      Split1 = Split1,
      Batch = Batch,
      UBatch = UBatch,
      Slots = Slots,
      Threads = Threads,
      ThreadsBatch = ThreadsBatch,
      CpuMaskBatch = CpuMaskBatch,
      CpuStrictBatch = CpuStrictBatch,
      PromptCache = PromptCache,
      CacheReuse = CacheReuse,
      SsePing = SsePing,
      Timeout = Timeout,
      Perf = Perf,
      SamplingEnabled = SamplingEnabled,
      Temp = Temp,
      TopK = TopK,
      TopP = TopP,
      MinP = MinP,
      RepeatPenalty = RepeatPenalty,
      RepeatLastN = RepeatLastN,
      PresencePenalty = PresencePenalty,
      FrequencyPenalty = FrequencyPenalty,
      Seed = Seed,
      // Контекст / KV-кэш (S9): режим, unified, перслотный лимит, кэш и чекпоинты.
      // 0/пусто в файле → VM-дефолт, билдер ставит серверные дефолты.
      Mode = ContextMode,
      UnifiedKv = UnifiedKv,
      PerSlotContextLimit = PerSlotContextLimit > 0 ? (int?)PerSlotContextLimit : null,
      CacheIdleSlots = CacheIdleSlots,
      KvOffload = KvOffload,
      CacheRamMiB = CacheRam > 0 ? (int?)CacheRam : null,
      CtxCheckpoints = CtxCheckpoints > 0 ? (int?)CtxCheckpoints : null,
      CheckpointMinStep = CheckpointMinStep > 0 ? (int?)CheckpointMinStep : null
    };

    private void FillModelSettings(ModelSettings ms)
    {
      ms.Alias = AliasText;
      // ms.AliasEdited управляется сеттером AliasText: правка вручную помечается там,
      // программная (при загрузке модели) — не помечает.
      ms.Context = Context;
      ms.KvK = KvK;
      ms.KvV = KvV;
      ms.Flash = Flash;
      ms.LoadMode = LoadMode;
      ms.LazyMode = LazyMode;
      ms.MtpChecked = MtpAvailable && MtpChecked;
      ms.DraftMax = DraftMax;
      ms.DraftMin = DraftMin;
      ms.DraftP = DraftP;
      ms.DraftK = DraftK;
      ms.DraftV = DraftV;
      ms.ExternalMtpHeadPath = ExternalMtpHeadPath;
      ms.ReasoningMode = ReasoningMode;
      ms.ReasonBudget = ReasonBudget;
      ms.ReasonBudgetMessage = ReasonBudgetMessage;
      ms.UseJinja = JinjaChecked;   // ms.JinjaEdited — только из сеттера (ручная правка)
      ms.MmprojPath = SelectedMmproj?.FullPath ?? "";
      ms.MmprojEnabled = MmprojAvailable && MmprojChecked;
      // Способности preserve/effort (S9): tri-state и строка усилия, сохраняются по-модельно.
      ms.ReasoningPreserve = ReasoningPreserve;
      ms.ReasoningEffort = ReasoningEffort;

      // F6 (L1/D1): по-модельные серверные параметры — пишем текущие VM-значения в профиль модели.
      // int? записываем через «0 → null», чтобы нейтральный дефолт не менял строку (CONTEXT §5.3).
      ms.Mode = ContextMode;
      ms.PerSlotContextLimit = PerSlotContextLimit > 0 ? PerSlotContextLimit : null;
      ms.KvOffload = KvOffload;
      ms.CacheRamMiB = CacheRam > 0 ? (int?)CacheRam : null;
      ms.CacheIdleSlots = CacheIdleSlots;
      ms.Batch = Batch;
      ms.UBatch = UBatch;
      ms.Slots = Slots;
      ms.Threads = Threads;
      ms.SamplingEnabled = SamplingEnabled;
      ms.Temp = Temp;
      ms.TopK = TopK;
      ms.TopP = TopP;
      ms.MinP = MinP;
      ms.RepeatPenalty = RepeatPenalty;
      ms.RepeatLastN = RepeatLastN;
      ms.PresencePenalty = PresencePenalty;
      ms.FrequencyPenalty = FrequencyPenalty;
      ms.Seed = Seed;

      // D2 (L2/D2): выгрузка хост-тензоров на GPU — tri-state по-модельно в профиль модели.
      ms.OpOffload = OpOffload;

      // D3: кэш MoE-экспертов в CPU — по-модельно в профиль модели (нейтральные дефолты).
      ms.MoeCacheMiB = MoeCacheMiB;
      ms.CpuMoe = CpuMoe;
      ms.NCpuMoe = NCpuMoe;

      // D4: RoPE / YaRN — по-модельно в профиль модели (нейтральные дефолты: "" / null / 0).
      ms.RopeScaling = RopeScaling;
      ms.RopeScale = RopeScale;
      ms.YarnOrigCtx = YarnOrigCtx;
      // Продвинутые: дефолт UI -1 = «не эмитировать» → в профиле null (чистый settings.json).
      ms.YarnExtFactor = YarnAdvancedToParam(YarnExtFactor);
      ms.YarnAttnFactor = YarnAdvancedToParam(YarnAttnFactor);
      ms.YarnBetaSlow = YarnAdvancedToParam(YarnBetaSlow);
      ms.YarnBetaFast = YarnAdvancedToParam(YarnBetaFast);
    }
  }
}
