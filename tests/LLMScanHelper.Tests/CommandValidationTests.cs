using System.Linq;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// S03: валидация комбинаций параметров (Error/Warning/Info). Каждое правило §4.2 ТЗ имеет
/// ≥1 тест на срабатывание и ≥1 на несрабатывание; отдельно — таблица «код→severity»,
/// комбинации, детерминизм порядка, отсутствие дублей. GgufInfo создаётся в памяти (без WPF
/// и без реального GGUF). Reasoning-предикаты (13–16) проверяются синтетикой: в S3 у них нет
/// входных в модели данных (end-to-end после S04/S05/S09 — см. отчёт).
/// </summary>
public class CommandValidationTests
{
  // ── Хелперы ────────────────────────────────────────────────────────────────

  private static GgufInfo Gguf(long contextLength = 131072, bool hasMtp = false) => new()
  {
    Arch = "llama",
    BlockCount = 48,
    ContextLength = contextLength,
    FileSize = 10_000_000_000L,
    MtpSize = hasMtp ? 1 : 0, // HasMtp вычисляется как MtpSize > 0
  };

  /// <summary>Разрешает конфиг так же, как CommandWarnings: p.ContextConfig ?? FromLegacy.</summary>
  private static ContextConfig Resolve(LlamaServerParams p)
    => p.ContextConfig ?? ContextConfig.FromLegacy(p.Slots, p.Context);

  private static IReadOnlyList<ValidationMessage> Validate(LlamaServerParams p, GgufInfo? g)
    => CommandValidation.Validate(p, g, Resolve(p));

  private static bool Has(IReadOnlyList<ValidationMessage> msgs, string ruleId)
    => msgs.Any(m => m.RuleId == ruleId);

  private static ValidationMessage? Find(IReadOnlyList<ValidationMessage> msgs, string ruleId)
    => msgs.FirstOrDefault(m => m.RuleId == ruleId);

  /// <summary>Уровень значимости найденного правила (null-оригнатор уже проверен через Has). CS8602-чистый доступ к Severity.</summary>
  private static ValidationSeverity SeverityOf(IReadOnlyList<ValidationMessage> msgs, string ruleId)
    => Find(msgs, ruleId)!.Severity;

  // ==================== Каталог: стабильные ID + таблица «код → severity» ==========

  [Fact]
  public void Catalog_CountAndContainsAllRules()
  {
    // Смена контракта (F1→F2): F1 объединил L1 (LoadModeNotAllowed) + L2 (5 правил) + RoPE → 25;
    // F2 добавил id ExternalMtpHeadTypeUnknown (E3: тип головы Unknown) → 26. Отклонение от
    // формулировки task.md «25 id»: все правила F1 легитимны, оба внешних правила (L1 + E3) живут.
    Assert.Equal(27, CommandValidation.All.Count());
    Assert.Equal(27, CommandValidation.Catalog.Count);
    foreach (string id in CommandValidation.All)
      Assert.True(CommandValidation.Catalog.ContainsKey(id), $"каталог не содержит {id}");
  }

  [Theory]
  [InlineData(CommandValidation.UbatchGtBatch, ValidationSeverity.Error)]
  [InlineData(CommandValidation.SlotsNonPositive, ValidationSeverity.Error)]
  [InlineData(CommandValidation.PerSlotNonPositive, ValidationSeverity.Error)]
  [InlineData(CommandValidation.PerSlotExceedsModelCtx, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.PerSlotCapIneffective, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.PerSlotLimitIgnoredByMode, ValidationSeverity.Info)]
  [InlineData(CommandValidation.TotalCtxExceedsModelCtx, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.CacheIdleSlotsWithoutRam, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.FitWithSplitModeTensor, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.KvTypeNotAllowed, ValidationSeverity.Error)]
  [InlineData(CommandValidation.MtpWithoutMtp, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.ExternalMtpHeadWithoutMtp, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.ExternalMtpHeadTypeUnknown, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.ManualSplitWithoutDevices, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.InvalidTensorSplit, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.ReasoningEffortUnsupported, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.ReasoningEffortUnknownList, ValidationSeverity.Info)]
  [InlineData(CommandValidation.ReasoningEffortInvalidValue, ValidationSeverity.Error)]
  [InlineData(CommandValidation.ReasonPreserveUnconfirmed, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.KvUnifiedOffWithManySlots, ValidationSeverity.Info)]
  [InlineData(CommandValidation.LoadModeNotAllowed, ValidationSeverity.Error)]
  [InlineData(CommandValidation.MoeCacheNegative, ValidationSeverity.Error)]
  [InlineData(CommandValidation.FitDisabledByOverrides, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.RopeScalingNotAllowed, ValidationSeverity.Error)]
  [InlineData(CommandValidation.RopeScaleWithoutCtx, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.RopeScaleWithScalingNone, ValidationSeverity.Warning)]
  [InlineData(CommandValidation.LazyModeWithoutMmap, ValidationSeverity.Warning)]
  public void Catalog_SeverityMatchesSpecification(string ruleId, ValidationSeverity expected)
    => Assert.Equal(expected, CommandValidation.Catalog[ruleId].Severity);

  // ==================== 1. UbatchGtBatch (Error) ======================================

  [Fact]
  public void UbatchGtBatch_UbatchGreaterThanBatch_FiresError()
  {
    var p = new LlamaServerParams { UBatch = 1024, Batch = 512 };
    var m = Find(Validate(p, Gguf()), CommandValidation.UbatchGtBatch);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
    Assert.Equal("-ub", m.Parameter);
  }

  [Fact]
  public void UbatchGtBatch_UbatchLessThanBatch_NoFinding()
  {
    var p = new LlamaServerParams { UBatch = 512, Batch = 2048 };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.UbatchGtBatch));
  }

  // ==================== 2. SlotsNonPositive (Error) ====================================

  [Fact]
  public void SlotsNonPositive_ZeroSlots_FiresError()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 0 } };
    var m = Find(Validate(p, Gguf()), CommandValidation.SlotsNonPositive);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
  }

  [Fact]
  public void SlotsNonPositive_NegativeSlots_FiresError()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = -5 } };
    Assert.True(Has(Validate(p, Gguf()), CommandValidation.SlotsNonPositive));
  }

  [Fact]
  public void SlotsNonPositive_PositiveOrAutoSlots_NoFinding()
  {
    var positive = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 2 } };
    var auto = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = null } };

    Assert.False(Has(Validate(positive, Gguf()), CommandValidation.SlotsNonPositive));
    Assert.False(Has(Validate(auto, Gguf()), CommandValidation.SlotsNonPositive));
  }

  // ==================== 3. PerSlotNonPositive (Error) ==================================

  [Fact]
  public void PerSlotNonPositive_ZeroLimit_FiresError()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, PerSlotContextLimit = 0 } };
    var m = Find(Validate(p, Gguf()), CommandValidation.PerSlotNonPositive);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
  }

  [Fact]
  public void PerSlotNonPositive_NegativeLimit_FiresError()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, PerSlotContextLimit = -1 } };
    Assert.True(Has(Validate(p, Gguf()), CommandValidation.PerSlotNonPositive));
  }

  [Fact]
  public void PerSlotNonPositive_PositiveOrUnsetLimit_NoFinding()
  {
    var positive = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, PerSlotContextLimit = 32768 } };
    var unset = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1 } };

    Assert.False(Has(Validate(positive, Gguf()), CommandValidation.PerSlotNonPositive));
    Assert.False(Has(Validate(unset, Gguf()), CommandValidation.PerSlotNonPositive));
  }

  // ==================== 4. PerSlotExceedsModelCtx (Warning) ===========================

  [Fact]
  public void PerSlotExceedsModelCtx_LimitAboveModelCtx_FiresWarning()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, PerSlotContextLimit = 200_000 } };
    var m = Find(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.PerSlotExceedsModelCtx);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void PerSlotExceedsModelCtx_LimitWithinModelCtx_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, PerSlotContextLimit = 65_536 } };
    Assert.False(Has(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.PerSlotExceedsModelCtx));
  }

  // ==================== 5. PerSlotCapIneffective (Warning) ============================

  [Fact]
  public void PerSlotCapIneffective_NonUnified_LimitAbovePerSlotShare_FiresWarning()
  {
    // unified OFF, -c 32768, 4 слота → ёмкость на слот 8192; лимит 10000 > 8192.
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 4, UnifiedKv = TriStateFlag.Off, Mode = ContextMode.TotalPool,
        TotalContext = 32_768, PerSlotContextLimit = 10_000,
      },
    };
    var m = Find(Validate(p, Gguf()), CommandValidation.PerSlotCapIneffective);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void PerSlotCapIneffective_NonUnified_LimitWithinPerSlotShare_NoFinding()
  {
    // лимит 5000 < 8192 → каппинг действует.
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 4, UnifiedKv = TriStateFlag.Off, Mode = ContextMode.TotalPool,
        TotalContext = 32_768, PerSlotContextLimit = 5_000,
      },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.PerSlotCapIneffective));
  }

  // ==================== 6. PerSlotLimitIgnoredByMode (Info) =======================

  // (a) TotalPool + лимит на слот → правило Info, текст с N и именем режима.
  [Fact]
  public void PerSlotLimitIgnoredByMode_TotalPoolWithLimit_FiresInfo()
  {
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 1, Mode = ContextMode.TotalPool, PerSlotContextLimit = 1024,
      },
    };
    var m = Find(Validate(p, Gguf()), CommandValidation.PerSlotLimitIgnoredByMode);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Info, m!.Severity);
    Assert.Contains("1024", m.Text);
    Assert.Contains("Общий пул", m.Text);
  }

  // (b) ModelDefault + лимит на слот → то же (лимит не эмитируется и тут).
  [Fact]
  public void PerSlotLimitIgnoredByMode_ModelDefaultWithLimit_FiresInfo()
  {
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 1, Mode = ContextMode.ModelDefault, PerSlotContextLimit = 1024,
      },
    };
    var m = Find(Validate(p, Gguf()), CommandValidation.PerSlotLimitIgnoredByMode);

    Assert.NotNull(m);
    Assert.Contains("По умолчанию модели", m!.Text);
  }

  // (c) PerSlotLimit + лимит на слот → правила нет (режим правильно использует лимит).
  [Fact]
  public void PerSlotLimitIgnoredByMode_PerSlotLimit_NoFinding()
  {
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 1, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 1024,
      },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.PerSlotLimitIgnoredByMode));
  }

  // (d) TotalPool + лимит не задан → правила нет.
  [Fact]
  public void PerSlotLimitIgnoredByMode_NoLimit_NoFinding()
  {
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.PerSlotLimitIgnoredByMode));
  }

  // Граница: лимит = 0 (не >0) → правила нет.
  [Fact]
  public void PerSlotLimitIgnoredByMode_ZeroLimit_NoFinding()
  {
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 1, Mode = ContextMode.TotalPool, PerSlotContextLimit = 0,
      },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.PerSlotLimitIgnoredByMode));
  }

  [Fact]
  public void PerSlotCapIneffective_UnifiedOn_LimitBelowFullPool_NoFalsePositive()
  {
    // unified ON: каждый слот = весь пул (32768). Лимит 30000 < 32768 → каппинг действует;
    // наивное сравнение с totalCtx/slots дало бы ложное срабатывание — его быть не должно.
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 4, UnifiedKv = TriStateFlag.On, Mode = ContextMode.TotalPool,
        TotalContext = 32_768, PerSlotContextLimit = 30_000,
      },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.PerSlotCapIneffective));
  }

  // ==================== 6. TotalCtxExceedsModelCtx (Warning, не Error) ================

  [Fact]
  public void TotalCtxExceedsModelCtx_CtxAboveModelCtx_FiresWarningNotError()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 200_000 } };
    var m = Find(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.TotalCtxExceedsModelCtx);

    Assert.NotNull(m);
    // Server каппит (n_ctx_slot), не падает → именно Warning, а не Error.
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void TotalCtxExceedsModelCtx_CtxWithinModelCtx_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 32_768 } };
    Assert.False(Has(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.TotalCtxExceedsModelCtx));
  }

  // ==================== 7. CacheIdleSlotsWithoutRam (Warning) ==========================

  [Fact]
  public void CacheIdleSlotsWithoutRam_IdleOnAndRamZero_FiresWarning()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On, CacheRam = 0 } };
    var m = Find(Validate(p, Gguf()), CommandValidation.CacheIdleSlotsWithoutRam);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void CacheIdleSlotsWithoutRam_IdleOnAndRamUnlimited_NoFalsePositive()
  {
    // cache-ram = -1 (no limit) ≠ 0 → предупреждения про 0 быть не должно.
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On, CacheRam = -1 } };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.CacheIdleSlotsWithoutRam));
  }

  [Fact]
  public void CacheIdleSlotsWithoutRam_IdleOnAndRamUnset_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On } };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.CacheIdleSlotsWithoutRam));
  }

  [Fact]
  public void CacheIdleSlotsWithoutRam_IdleDefaultAndRamZero_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.Default, CacheRam = 0 } };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.CacheIdleSlotsWithoutRam));
  }

  // ==================== 8. FitWithSplitModeTensor (Warning) ===========================

  [Fact]
  public void FitWithSplitModeTensor_AutoAndTensor_FiresWarning()
  {
    var p = new LlamaServerParams { ModeIndex = 0, SplitMode = "tensor" };
    var m = Find(Validate(p, Gguf()), CommandValidation.FitWithSplitModeTensor);

    Assert.NotNull(m);
    // Server НЕ падает: fit.cpp молча отключает --fit (throw перехвачен в LOG_WRN) → Warning.
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void FitWithSplitModeTensor_ManualAndTensor_NoError()
  {
    // MANUAL: --fit off → tensor безопасно. Error быть не должно (§6 ТЗ).
    var p = new LlamaServerParams { ModeIndex = 1, SplitMode = "tensor", DevicesText = "CUDA0,CUDA1" };
    var msgs = Validate(p, Gguf());

    Assert.False(Has(msgs, CommandValidation.FitWithSplitModeTensor));
    Assert.DoesNotContain(msgs, m => m.Severity == ValidationSeverity.Error);
  }

  [Fact]
  public void FitWithSplitModeTensor_AutoAndNonTensor_NoFinding()
  {
    foreach (string sm in new[] { "layer", "row", "none" })
    {
      var p = new LlamaServerParams { ModeIndex = 0, SplitMode = sm };
      Assert.False(Has(Validate(p, Gguf()), CommandValidation.FitWithSplitModeTensor), $"{sm}");
    }
  }

  // ==================== 9. KvTypeNotAllowed (Error) ===================================

  [Fact]
  public void KvTypeNotAllowed_InvalidKvK_FiresError()
  {
    var p = new LlamaServerParams { KvK = "q9_9" };
    var m = Find(Validate(p, Gguf()), CommandValidation.KvTypeNotAllowed);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
    Assert.Equal("-ctk", m.Parameter);
  }

  [Fact]
  public void KvTypeNotAllowed_InvalidKvV_FiresError()
  {
    var p = new LlamaServerParams { KvV = "f64" };
    var m = Find(Validate(p, Gguf()), CommandValidation.KvTypeNotAllowed);

    Assert.NotNull(m);
    Assert.Equal("-ctv", m!.Parameter);
  }

  [Fact]
  public void KvTypeNotAllowed_AllValidTypes_NoFinding()
  {
    var p = new LlamaServerParams { KvK = "q8_0", KvV = "f16" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.KvTypeNotAllowed));
  }

  [Fact]
  public void KvTypeNotAllowed_InvalidDraftTypesWhenMtpInactive_NoFalsePositive()
  {
    // MTP не активен → draft-типы не эмитируются → проверки по ним быть не должно.
    var p = new LlamaServerParams { MtpChecked = false, DraftK = "q9_9", DraftV = "f64" };
    Assert.False(Has(Validate(p, Gguf(hasMtp: true)), CommandValidation.KvTypeNotAllowed));
  }

  [Fact]
  public void KvTypeNotAllowed_InvalidDraftTypesWhenMtpActive_FiresError()
  {
    var p = new LlamaServerParams
    {
      MtpAvailable = true, MtpChecked = true, DraftK = "q9_9", DraftV = "q8_0",
    };
    var m = Find(Validate(p, Gguf(hasMtp: true)), CommandValidation.KvTypeNotAllowed);

    Assert.NotNull(m);
    Assert.Equal("--spec-draft-type-k", m!.Parameter);
  }

  // ==================== 12. LoadModeNotAllowed (Error) ================================

  [Theory]
  [InlineData("auto")]
  [InlineData("none")]
  [InlineData("mmap")]
  [InlineData("mlock")]
  [InlineData("mmap+mlock")]
  [InlineData("dio")]
  public void LoadModeNotAllowed_AllowedValues_NoFinding(string value)
  {
    var p = new LlamaServerParams { LoadMode = value };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.LoadModeNotAllowed));
  }

  [Theory]
  [InlineData("f42")]
  [InlineData("FAT32")]
  [InlineData("auto ")]
  public void LoadModeNotAllowed_DisallowedValues_FiresError(string value)
  {
    var p = new LlamaServerParams { LoadMode = value };
    var m = Find(Validate(p, Gguf()), CommandValidation.LoadModeNotAllowed);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
    Assert.Equal("--load-mode", m.Parameter);
  }

  [Fact]
  public void LoadModeNotAllowed_EmptyString_NoFinding()
  {
    // "" = нейтральный дефолт (не эмитируется) → валидация не срабатывает.
    var p = new LlamaServerParams { LoadMode = "" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.LoadModeNotAllowed));
  }

  // ==================== 12b. LazyModeWithoutMmap (Warning) ============================
  // --lazy-mode on требует mmap (common/arg.cpp:2675); при --load-mode без mmap
  // (none/mlock/dio) ленивое чтение эмбеддинг-слоя не включится.

  [Theory]
  [InlineData("none")]
  [InlineData("mlock")]
  [InlineData("dio")]
  public void LazyModeWithoutMmap_OnWithNonMmapLoadMode_FiresWarning(string loadMode)
  {
    var p = new LlamaServerParams { LazyMode = "on", LoadMode = loadMode };
    var m = Find(Validate(p, Gguf()), CommandValidation.LazyModeWithoutMmap);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
    Assert.Equal("--lazy-mode", m.Parameter);
  }

  [Theory]
  [InlineData("")] // серверный дефолт (auto) = mmap → предупреждения нет
  [InlineData("mmap")]
  [InlineData("mmap+mlock")]
  public void LazyModeWithoutMmap_OnWithMmapLoadMode_NoFinding(string loadMode)
  {
    var p = new LlamaServerParams { LazyMode = "on", LoadMode = loadMode };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.LazyModeWithoutMmap));
  }

  [Fact]
  public void LazyModeWithoutMmap_OffWithNonMmapLoadMode_NoFinding()
  {
    var p = new LlamaServerParams { LazyMode = "off", LoadMode = "none" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.LazyModeWithoutMmap));
  }

  [Fact]
  public void LazyModeLacksMmap_Predicate_Direct()
  {
    Assert.True(CommandValidation.LazyModeLacksMmap("on", "none"));
    Assert.True(CommandValidation.LazyModeLacksMmap("ON", "dio")); // без учёта регистра
    Assert.False(CommandValidation.LazyModeLacksMmap("on", ""));   // дефолт = mmap
    Assert.False(CommandValidation.LazyModeLacksMmap("on", "mmap"));
    Assert.False(CommandValidation.LazyModeLacksMmap("off", "none"));
    Assert.False(CommandValidation.LazyModeLacksMmap("auto", "none")); // не «on»
  }

  // ==================== 10. MtpWithoutMtp (Warning) ====================================

  [Fact]
  public void MtpWithoutMtp_MtpCheckedButModelHasNoMtp_FiresWarning()
  {
    var p = new LlamaServerParams { MtpAvailable = true, MtpChecked = true };
    var m = Find(Validate(p, Gguf(hasMtp: false)), CommandValidation.MtpWithoutMtp);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void MtpWithoutMtp_MtpNotChecked_NoFinding()
  {
    var p = new LlamaServerParams { MtpAvailable = false, MtpChecked = false };
    Assert.False(Has(Validate(p, Gguf(hasMtp: false)), CommandValidation.MtpWithoutMtp));
  }

  [Fact]
  public void MtpWithoutMtp_MtpCheckedAndModelHasMtp_NoFinding()
  {
    var p = new LlamaServerParams { MtpAvailable = true, MtpChecked = true };
    Assert.False(Has(Validate(p, Gguf(hasMtp: true)), CommandValidation.MtpWithoutMtp));
  }

  // Внешняя голова (standalone draft) работает и без встроенной MTP — поэтому MtpWithoutMtp
  // не даем, когда голова выбрана (штатный сценарий, а не ошибка).
  [Fact]
  public void MtpWithoutMtp_ExternalHeadChosen_NoFinding()
  {
    var p = new LlamaServerParams { MtpAvailable = false, MtpChecked = true, SelectedExternalMtpHead = new ExternalMtpHead { Path = "/models/head-mtp.gguf", Kind = ExternalMtpHeadKind.Mtp } };
    Assert.False(Has(Validate(p, Gguf(hasMtp: false)), CommandValidation.MtpWithoutMtp));
  }

  // ==================== 10a. ExternalMtpHeadWithoutMtp (Warning, L1) ====================
  // L1: голова выбрана (путь задан), но MTP выключен (MtpChecked=false) — черновик не эмитится.

  [Fact]
  public void ExternalMtpHeadWithoutMtp_HeadSetButMtpOff_FiresWarning()
  {
    var p = new LlamaServerParams { MtpChecked = false, SelectedExternalMtpHead = new ExternalMtpHead { Path = "/models/head-mtp.gguf", Kind = ExternalMtpHeadKind.Mtp } };
    var m = Find(Validate(p, Gguf(hasMtp: false)), CommandValidation.ExternalMtpHeadWithoutMtp);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
    Assert.Equal("--spec-draft-model", m.Parameter);
  }

  [Fact]
  public void ExternalMtpHeadWithoutMtp_HeadSetAndMtpOn_NoFinding()
  {
    var p = new LlamaServerParams { MtpChecked = true, SelectedExternalMtpHead = new ExternalMtpHead { Path = "/models/head-mtp.gguf", Kind = ExternalMtpHeadKind.Mtp } };
    Assert.False(Has(Validate(p, Gguf(hasMtp: false)), CommandValidation.ExternalMtpHeadWithoutMtp));
  }

  [Fact]
  public void ExternalMtpHeadWithoutMtp_NoHead_NoFinding()
  {
    var p = new LlamaServerParams { MtpChecked = false };
    Assert.False(Has(Validate(p, Gguf(hasMtp: false)), CommandValidation.ExternalMtpHeadWithoutMtp));
  }

  // ==================== 10b. ExternalMtpHeadTypeUnknown (Warning, E3) ===================
  // E3 / F2 (новый id): голова прикреплена (путь задан), но её тип не определён по GGUF (Unknown)
  // — builder не эмитит --spec-type/--spec-draft-model. СМЕНА КОНТРАКТА (F2): раньше этот смысл
  // тестировался под id ExternalMtpHeadWithoutMtp; теперь — под новым id ExternalMtpHeadTypeUnknown.

  [Fact]
  public void ExternalMtpHeadTypeUnknown_UnknownHeadWithPath_FiresWarning()
  {
    var p = new LlamaServerParams
    {
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\unreadable-head.gguf", Kind = ExternalMtpHeadKind.Unknown },
    };
    var m = Find(Validate(p, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
    Assert.Equal("--spec-type", m.Parameter);
  }

  [Fact]
  public void ExternalMtpHeadTypeUnknown_NoHead_NoFinding()
  {
    // Голова не выбрана (SelectedExternalMtpHead = null) — предупреждения нет.
    var p = new LlamaServerParams();
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown));
  }

  [Fact]
  public void ExternalMtpHeadTypeUnknown_MtpHead_NoFinding()
  {
    // Тип определён (Mtp) — голова будет использована, предупреждение не нужно.
    var p = new LlamaServerParams
    {
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\mtp-head.gguf", Kind = ExternalMtpHeadKind.Mtp },
    };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown));
  }

  // ==================== 10c. F3: два warning'а — разные id, условие ведёт выбранная голова ==========

  [Fact]
  public void ExternalMtp_TwoWarnings_DistinctIds_HeadDriven()
  {
    // Mtp-голова + MtpChecked вкл → ни одного из двух warning'ов (готово к эмиссии).
    var ok = new LlamaServerParams { MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = "/m/h.gguf", Kind = ExternalMtpHeadKind.Mtp } };
    Assert.False(Has(Validate(ok, Gguf()), CommandValidation.ExternalMtpHeadWithoutMtp));
    Assert.False(Has(Validate(ok, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown));

    // Mtp-голова + MtpChecked выкл → только ExternalMtpHeadWithoutMtp (не TypeUnknown).
    var mtpOff = new LlamaServerParams { MtpChecked = false,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = "/m/h.gguf", Kind = ExternalMtpHeadKind.Mtp } };
    Assert.True(Has(Validate(mtpOff, Gguf()), CommandValidation.ExternalMtpHeadWithoutMtp));
    Assert.False(Has(Validate(mtpOff, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown));

    // Unknown-голова + MtpChecked вкл → только ExternalMtpHeadTypeUnknown (не WithoutMtp).
    var unknownOn = new LlamaServerParams { MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = "/m/u.gguf", Kind = ExternalMtpHeadKind.Unknown } };
    Assert.False(Has(Validate(unknownOn, Gguf()), CommandValidation.ExternalMtpHeadWithoutMtp));
    Assert.True(Has(Validate(unknownOn, Gguf()), CommandValidation.ExternalMtpHeadTypeUnknown));

    // Два id — разные строки (нет коллизии семантик, B-8 закрыт).
    Assert.NotEqual(CommandValidation.ExternalMtpHeadWithoutMtp, CommandValidation.ExternalMtpHeadTypeUnknown);
  }

  // ==================== 11. ManualSplitWithoutDevices (Warning) =======================

  [Fact]
  public void ManualSplitWithoutDevices_ManualAndEmptyDevices_FiresWarning()
  {
    var p = new LlamaServerParams { ModeIndex = 1, DevicesText = "" };
    var m = Find(Validate(p, Gguf()), CommandValidation.ManualSplitWithoutDevices);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void ManualSplitWithoutDevices_ManualAndWhitespaceDevices_FiresWarning()
  {
    var p = new LlamaServerParams { ModeIndex = 1, DevicesText = "  ,  " };
    Assert.True(Has(Validate(p, Gguf()), CommandValidation.ManualSplitWithoutDevices));
  }

  [Fact]
  public void ManualSplitWithoutDevices_AutoMode_NoFinding()
  {
    // AUTO не требует явной раскладки → правило не по MANUAL-режиму.
    var p = new LlamaServerParams { ModeIndex = 0, DevicesText = "" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.ManualSplitWithoutDevices));
  }

  [Fact]
  public void ManualSplitWithoutDevices_ManualAndDevicesPresent_NoFinding()
  {
    var p = new LlamaServerParams { ModeIndex = 1, DevicesText = "CUDA0,CUDA1" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.ManualSplitWithoutDevices));
  }

  // ==================== 12. InvalidTensorSplit (Warning) ==============================

  [Fact]
  public void InvalidTensorSplit_MoreProportionsThanDevices_FiresWarning()
  {
    // 2 ненулевые пропорции, но выбрано 1 устройство → раскладка не соответствует намерению.
    var p = new LlamaServerParams { ModeIndex = 1, SplitMode = "layer", Split0 = 3, Split1 = 1, DevicesText = "CUDA0" };
    var m = Find(Validate(p, Gguf()), CommandValidation.InvalidTensorSplit);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void InvalidTensorSplit_ProportionsMatchDevices_NoFinding()
  {
    var p = new LlamaServerParams { ModeIndex = 1, SplitMode = "layer", Split0 = 3, Split1 = 1, DevicesText = "CUDA0,CUDA1" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.InvalidTensorSplit));
  }

  [Fact]
  public void InvalidTensorSplit_SingleProportionSingleDevice_NoFinding()
  {
    // 1 ненулевая пропорция на 1 устройство → валидно (всё на одну карту).
    var p = new LlamaServerParams { ModeIndex = 1, SplitMode = "layer", Split0 = 3, Split1 = 0, DevicesText = "CUDA0" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.InvalidTensorSplit));
  }

  [Fact]
  public void InvalidTensorSplit_SplitModeNone_NoFinding()
  {
    // split-mode none → --tensor-split не эмитируется → правило не срабатывает.
    var p = new LlamaServerParams { ModeIndex = 1, SplitMode = "none", Split0 = 3, Split1 = 1, DevicesText = "CUDA0" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.InvalidTensorSplit));
  }

  // ==================== 17. KvUnifiedOffWithManySlots (Info) ==========================

  [Fact]
  public void KvUnifiedOffWithManySlots_UnifiedOffAndMultipleSlots_FiresInfo()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 3, UnifiedKv = TriStateFlag.Off } };
    var m = Find(Validate(p, Gguf()), CommandValidation.KvUnifiedOffWithManySlots);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Info, m!.Severity);
  }

  [Fact]
  public void KvUnifiedOffWithManySlots_UnifiedOffAndSingleSlot_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, UnifiedKv = TriStateFlag.Off } };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.KvUnifiedOffWithManySlots));
  }

  [Fact]
  public void KvUnifiedOffWithManySlots_UnifiedOnAndMultipleSlots_NoFinding()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 3, UnifiedKv = TriStateFlag.On } };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.KvUnifiedOffWithManySlots));
  }

  // ==================== 20–21. MoE-кэш (MoeCacheNegative / FitDisabledByOverrides) ==========

  [Fact]
  public void MoeCacheNegatives_MoeCacheMiBNegative_FiresError()
  {
    var m = Find(Validate(new LlamaServerParams { MoeCacheMiB = -1 }, Gguf()), CommandValidation.MoeCacheNegative);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Error, m!.Severity);
    Assert.Equal("--moe-cache-mib", m.Parameter);
  }

  [Fact]
  public void MoeCacheNegatives_MoeCacheMiBZero_NoFinding()
  {
    Assert.False(Has(Validate(new LlamaServerParams { MoeCacheMiB = 0 }, Gguf()), CommandValidation.MoeCacheNegative));
  }

  [Fact]
  public void MoeCacheNegatives_MoeCacheMiBPositive_NoFinding()
  {
    Assert.False(Has(Validate(new LlamaServerParams { MoeCacheMiB = 4096 }, Gguf()), CommandValidation.MoeCacheNegative));
  }

  [Fact]
  public void FitDisabledByOverrides_CpuMoe_FiresWarning()
  {
    var m = Find(Validate(new LlamaServerParams { CpuMoe = true }, Gguf()), CommandValidation.FitDisabledByOverrides);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void FitDisabledByOverrides_NCpuMoe_FiresWarning()
  {
    var m = Find(Validate(new LlamaServerParams { NCpuMoe = 5 }, Gguf()), CommandValidation.FitDisabledByOverrides);

    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
  }

  [Fact]
  public void FitDisabledByOverrides_None_NoFinding()
  {
    Assert.False(Has(Validate(new LlamaServerParams(), Gguf()), CommandValidation.FitDisabledByOverrides));
  }

  // ==================== 13–16. Reasoning-предикаты (синтетика) ==========================
  // В S3 у правил 13–16 нет входных в модели данных (нет полей effort/preserve в
  // LlamaServerParams и нет capability-вердиктов GgufInfo). Логика условий — чистые предикаты;
  // здесь проверяется их корректность синтетикой. End-to-end подключение — после S04/S05/S09.

  [Fact]
  public void EffortUnsupported_Predicate_SelectedButTemplateLacksIt()
  {
    Assert.True(CommandValidation.EffortUnsupported(userEffortSelected: true, templateSupportsEffort: false));
    Assert.False(CommandValidation.EffortUnsupported(userEffortSelected: false, templateSupportsEffort: false));
    Assert.False(CommandValidation.EffortUnsupported(userEffortSelected: true, templateSupportsEffort: true));
  }

  [Fact]
  public void EffortUnknownListValue_Predicate_SupportedButListUndetermined()
  {
    // поддерживается, список не определён, значение вне серверного набора → Info (не блокируем).
    Assert.True(CommandValidation.EffortUnknownListValue(templateSupportsEffort: true, valueListDefined: false, "ultra"));
    // значение из серверного набора → не срабатывает.
    Assert.False(CommandValidation.EffortUnknownListValue(templateSupportsEffort: true, valueListDefined: false, "low"));
    // список определён → не срабатывает (есть точный список).
    Assert.False(CommandValidation.EffortUnknownListValue(templateSupportsEffort: true, valueListDefined: true, "ultra"));
    // effort не поддерживается → не это правило.
    Assert.False(CommandValidation.EffortUnknownListValue(templateSupportsEffort: false, valueListDefined: false, "ultra"));
  }

  [Fact]
  public void EffortInvalidValue_Predicate_OutsideServerSet()
  {
    // вне серверного набора → Error.
    Assert.True(CommandValidation.EffortInvalidValue("ultra"));
    Assert.True(CommandValidation.EffortInvalidValue(""));
    // из серверного набора (default/minimal/low/medium/high/xhigh/max) → не срабатывает.
    foreach (string ok in new[] { "default", "minimal", "low", "medium", "high", "xhigh", "max" })
      Assert.False(CommandValidation.EffortInvalidValue(ok), $"{ok}");
  }

  [Fact]
  public void PreserveUnconfirmed_Predicate_EnabledButTemplateUnconfirmed()
  {
    Assert.True(CommandValidation.PreserveUnconfirmed(preserveEnabled: true, templateSupportsPreserve: false));
    Assert.False(CommandValidation.PreserveUnconfirmed(preserveEnabled: false, templateSupportsPreserve: false));
    Assert.False(CommandValidation.PreserveUnconfirmed(preserveEnabled: true, templateSupportsPreserve: true));
  }

  // ==================== Комбинации (§6 ТЗ) =============================================

  [Fact]
  public void Combination_MultipleIndependentRules_AllFire()
  {
    // -ub > -b; -c > ctx модели; невалидный KV-тип → три независимых правила одновременно.
    var p = new LlamaServerParams
    {
      UBatch = 1024, Batch = 512, KvK = "q9_9",
      ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 200_000 },
    };
    var msgs = Validate(p, Gguf(contextLength: 131_072));

    Assert.True(Has(msgs, CommandValidation.UbatchGtBatch), "UbatchGtBatch");
    Assert.True(Has(msgs, CommandValidation.TotalCtxExceedsModelCtx), "TotalCtxExceedsModelCtx");
    Assert.True(Has(msgs, CommandValidation.KvTypeNotAllowed), "KvTypeNotAllowed");
  }

  [Fact]
  public void Combination_CacheRamZeroAndIdleSlotsOn_FiresCacheRule()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On, CacheRam = 0 } };
    Assert.True(Has(Validate(p, Gguf()), CommandValidation.CacheIdleSlotsWithoutRam));
  }

  [Fact]
  public void Combination_PerSlotAboveModelCtxAndIneffectiveCap_BothFire()
  {
    // лимит > ctx модели (PerSlotExceedsModelCtx) И лимит > ёмкости пула на слот (PerSlotCapIneffective).
    var p = new LlamaServerParams
    {
      ContextConfig = new ContextConfig
      {
        Slots = 4, UnifiedKv = TriStateFlag.Off, Mode = ContextMode.TotalPool,
        TotalContext = 32_768, PerSlotContextLimit = 200_000,
      },
    };
    var msgs = Validate(p, Gguf(contextLength: 131_072));

    Assert.True(Has(msgs, CommandValidation.PerSlotExceedsModelCtx), "PerSlotExceedsModelCtx");
    Assert.True(Has(msgs, CommandValidation.PerSlotCapIneffective), "PerSlotCapIneffective");
  }

  // ==================== Детерминизм и дубли ===========================================

  [Fact]
  public void Validate_RepeatedCalls_ProduceIdenticalOrderAndContent()
  {
    var p = new LlamaServerParams
    {
      UBatch = 1024, Batch = 512, KvK = "q9_9", ModeIndex = 0, SplitMode = "tensor",
      ContextConfig = new ContextConfig
      {
        Slots = 3, UnifiedKv = TriStateFlag.Off, Mode = ContextMode.TotalPool,
        TotalContext = 200_000, PerSlotContextLimit = 200_000,
        CacheIdleSlots = TriStateFlag.On, CacheRam = 0,
      },
    };
    var g = Gguf(contextLength: 131_072);

    var first = Validate(p, g).Select(m => $"{m.Severity}|{m.RuleId}|{m.Parameter}|{m.Text}").ToList();
    var second = Validate(p, g).Select(m => $"{m.Severity}|{m.RuleId}|{m.Parameter}|{m.Text}").ToList();

    Assert.Equal(first, second);
  }

  [Fact]
  public void Validate_NoDuplicateRuleParameterPair()
  {
    // «Кухонная мойка»: много проблем одновременно → ни одна пара (RuleId, Parameter) не дублируется.
    var p = new LlamaServerParams
    {
      UBatch = 1024, Batch = 512, KvK = "q9_9", KvV = "f64",
      ModeIndex = 1, SplitMode = "layer", Split0 = 3, Split1 = 1, DevicesText = "CUDA0",
      MtpAvailable = true, MtpChecked = true,
      ContextConfig = new ContextConfig
      {
        Slots = 0, UnifiedKv = TriStateFlag.Off, Mode = ContextMode.TotalPool,
        TotalContext = 200_000, PerSlotContextLimit = -1,
        CacheIdleSlots = TriStateFlag.On, CacheRam = 0,
      },
    };
    var msgs = Validate(p, Gguf(contextLength: 131_072, hasMtp: false));

    var keys = msgs.Select(m => $"{m.RuleId}::{m.Parameter}").ToList();
    Assert.Equal(keys.Count, keys.Distinct().Count());
  }

  // ==================== Baseline: дефолты не дают новых findings =======================

  [Fact]
  public void Validate_DefaultParamsWithLargeCtxModel_NoFindings()
  {
    // Дефолтный LlamaServerParams + модель с большим ctx: валидация молчит →
    // baseline-состав предупреждений не меняется (критерий #4 ТЗ).
    var p = new LlamaServerParams();
    var msgs = Validate(p, Gguf(contextLength: 131_072));

    Assert.Empty(msgs);
  }

  // ==================== Интеграция: дедупликация валидация ↔ baseline ================
  // CommandWarnings.Build = findings (не покрытые baseline) + baseline. Тексты, которые
  // совпадают с baseline (ubatch, cache-ram), не дублируются; порядок/состав baseline
  // сохраняются побайтово.

  [Fact]
  public void Integration_UbatchGtBatch_NoDuplicateWithBaseline()
  {
    var p = new LlamaServerParams { UBatch = 1024, Batch = 512 };
    var warnings = LlamaServerCommandBuilder.BuildWarnings(p, Gguf(contextLength: 131_072));

    // Правило и baseline-эвристика дают идентичный текст → ровно одно вхождение.
    var ubatchCount = warnings.Count(s => s.StartsWith("ubatch не должен", StringComparison.Ordinal));
    Assert.Equal(1, ubatchCount);
  }

  [Fact]
  public void Integration_CacheIdleSlotsWithoutRam_NoDuplicateWithBaseline()
  {
    var p = new LlamaServerParams { ContextConfig = new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On, CacheRam = 0 } };
    var warnings = LlamaServerCommandBuilder.BuildWarnings(p, Gguf(contextLength: 131_072));

    var count = warnings.Count(s => s.StartsWith("--cache-idle-slots запрашивается", StringComparison.Ordinal));
    Assert.Equal(1, count);
  }

  [Fact]
  public void Integration_DefaultParams_BaselineCompositionUnchanged()
  {
    // Дефолты + модель с большим ctx: findings пусты → состав = ровно baseline (без новых сообщений).
    var p = new LlamaServerParams();
    var warnings = LlamaServerCommandBuilder.BuildWarnings(p, Gguf(contextLength: 131_072));

    // В дефолтном наборе нет ни одного findings-специфического текста валидации.
    Assert.DoesNotContain(warnings, s =>
      s.StartsWith("Число слотов", StringComparison.Ordinal) ||
      s.StartsWith("Лимит контекста на слот", StringComparison.Ordinal) ||
      s.StartsWith("AUTO (--fit on) + split-mode tensor", StringComparison.Ordinal) ||
      s.StartsWith("Тип KV", StringComparison.Ordinal));
  }

  // ==================== 20-22. RoPE / YaRN =============================================

  [Fact]
  public void RopeScalingNotAllowed_InvalidType_FiresError()
  {
    var p = new LlamaServerParams { RopeScaling = "foo" };
    var msgs = Validate(p, Gguf());
    Assert.True(Has(msgs, CommandValidation.RopeScalingNotAllowed));
    Assert.Equal(ValidationSeverity.Error, SeverityOf(msgs, CommandValidation.RopeScalingNotAllowed));
  }

  [Theory]
  [InlineData("none")]
  [InlineData("linear")]
  [InlineData("yarn")]
  public void RopeScalingAllowed_TypesDoNotFire(string type)
  {
    var p = new LlamaServerParams { RopeScaling = type };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.RopeScalingNotAllowed));
  }

  [Fact]
  public void RopeScaleWithScalingNone_FiresWarning()
  {
    var p = new LlamaServerParams { RopeScaling = "none", RopeScale = 2.0 };
    var msgs = Validate(p, Gguf());
    Assert.True(Has(msgs, CommandValidation.RopeScaleWithScalingNone));
    Assert.Equal(ValidationSeverity.Warning, SeverityOf(msgs, CommandValidation.RopeScaleWithScalingNone));
  }

  [Fact]
  public void RopeScaleWithScalingNone_NoScale_DoesNotFire()
  {
    var p = new LlamaServerParams { RopeScaling = "none" };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.RopeScaleWithScalingNone));
  }

  [Fact]
  public void RopeScaleWithoutCtx_FiresWarning()
  {
    // scale 2 × orig-ctx 32768 = 65536 > Context 32768 → эффекта нет.
    var p = new LlamaServerParams { RopeScale = 2.0, YarnOrigCtx = 32768, Context = 32768 };
    var msgs = Validate(p, Gguf());
    Assert.True(Has(msgs, CommandValidation.RopeScaleWithoutCtx));
    Assert.Equal(ValidationSeverity.Warning, SeverityOf(msgs, CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_CtxRaised_DoesNotFire()
  {
    // -c поднят выше scale × orig-ctx → предупреждение не срабатывает.
    var p = new LlamaServerParams { RopeScale = 2.0, YarnOrigCtx = 32768, Context = 131072 };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_ScaleOne_DoesNotFire()
  {
    var p = new LlamaServerParams { RopeScale = 1.0, YarnOrigCtx = 32768, Context = 4096 };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_NoOrigCtx_DoesNotFire()
  {
    // orig-ctx не задан (0) → нечего сравнивать, предупреждение не даём.
    var p = new LlamaServerParams { RopeScale = 4.0, YarnOrigCtx = 0, Context = 4096 };
    Assert.False(Has(Validate(p, Gguf()), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_ContextZero_FiresWarning()
  {
    // -c = 0 (из модели) < scale × orig-ctx → эффект сомнителен.
    var p = new LlamaServerParams { RopeScale = 2.0, YarnOrigCtx = 32768, Context = 0 };
    Assert.True(Has(Validate(p, Gguf()), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void Validation_DefaultParams_NoRopeMessages()
  {
    var p = new LlamaServerParams();
    var msgs = Validate(p, Gguf());
    Assert.False(Has(msgs, CommandValidation.RopeScalingNotAllowed));
    Assert.False(Has(msgs, CommandValidation.RopeScaleWithScalingNone));
    Assert.False(Has(msgs, CommandValidation.RopeScaleWithoutCtx));
  }

  // ==================== m-6. RopeScaleWithoutCtx: разрешённый контекст (ContextConfig) ==========
  // m-6: RuleRope раньше брал плоский p.Context; для ModelDefault сервер использует
  // context_length модели (n_ctx_slot), а не -c. Проверка — что правило смотрит на
  // ctx.TotalContext (уже разрешённый FromContextResolver), а не на сырой -c.

  [Fact]
  public void RopeScaleWithoutCtx_ModelDefault_UsesModelCtx_NoFalsePositive()
  {
    // ModelDefault: total = context_length модели = 131072 (из Gguf), несмотря на сырой -c 8192.
    // scale 2 × orig 32768 = 65536 < 131072 → эффекта достаточно → предупреждения НЕ должно быть
    // (наивная проверка по p.Context = 8192 дала бы ложное срабатывание).
    var p = new LlamaServerParams
    {
      RopeScale = 2.0, YarnOrigCtx = 32768, Context = 8192,
      ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.ModelDefault },
    };
    Assert.False(Has(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_ModelDefault_SmallModelCtx_Fires()
  {
    // ModelDefault, но у модели сам ctx мал (32768): scale 2 × orig 32768 = 65536 > 32768 → да.
    var p = new LlamaServerParams
    {
      RopeScale = 2.0, YarnOrigCtx = 32768, Context = 8192,
      ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.ModelDefault },
    };
    var m = Find(Validate(p, Gguf(contextLength: 32_768)), CommandValidation.RopeScaleWithoutCtx);
    Assert.NotNull(m);
    Assert.Equal(ValidationSeverity.Warning, m!.Severity);
    // В тексте — разрешённый контекст модели (32768), а не сырой -c (8192).
    Assert.Contains("32768", m.Text);
    Assert.DoesNotContain("8192", m.Text);
  }

  [Fact]
  public void RopeScaleWithoutCtx_TotalPool_UsesTotalContext()
  {
    // TotalPool: total = TotalContext = 200000; сырой -c 8192 не при чём.
    var p = new LlamaServerParams
    {
      RopeScale = 2.0, YarnOrigCtx = 32768, Context = 8192,
      ContextConfig = new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 200_000 },
    };
    Assert.False(Has(Validate(p, Gguf(contextLength: 32_768)), CommandValidation.RopeScaleWithoutCtx));
  }

  [Fact]
  public void RopeScaleWithoutCtx_PerSlotLimit_UsesComputedTotal()
  {
    // PerSlotLimit: total = Slots × PerSlotContextLimit = 2 × 16384 = 32768 < scale 2 × orig 32768 = 65536 → да.
    var p = new LlamaServerParams
    {
      RopeScale = 2.0, YarnOrigCtx = 32768, Context = 8192,
      ContextConfig = new ContextConfig { Slots = 2, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 16384 },
    };
    var m = Find(Validate(p, Gguf(contextLength: 131_072)), CommandValidation.RopeScaleWithoutCtx);
    Assert.NotNull(m);
    Assert.Contains("32768", m!.Text);
    Assert.DoesNotContain("8192", m.Text);
  }

// __S03_PART2__
}