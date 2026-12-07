using System;
using System.Collections.Generic;
using LlmScanHelper.Models.Gpu;
using LlmScanHelper.Models.Kv;

namespace LlmScanHelper.Models.Command;

/// <summary>
/// Уровень значимости сообщения валидации (S03). Error — сервер упадёт/отклонит команду;
/// Warning — сервер запустится, но с каппингом/деградацией; Info — пояснение, не ошибка.
/// </summary>
public enum ValidationSeverity { Error, Warning, Info }

/// <summary>
/// Сообщение валидации (S03): уровень + стабильный идентификатор правила + текст на русском
/// + опционально имя связанного параметра. Идентификатор (<see cref="RuleId"/>) — основной
/// способ ссылаться на finding (тесты/ревьюеры/отчёты), а не по тексту.
/// </summary>
public sealed record ValidationMessage(ValidationSeverity Severity, string RuleId, string Text, string? Parameter);

/// <summary>
/// Валидация комбинаций параметров llama-server (S03). Чистая функция: без UI, без I/O,
/// без форматирования «для экрана». 17 правил (§4.2 ТЗ), каждое со стабильным идентификатором
/// и обоснованием в help/исходнике cd959bae9 (таблица — в отчёте S03). Порядок выдачи
/// детерминирован (фиксированный порядок проверки). Правила не запрещают то, что сервер
/// реально допускает: «запрет» (Error) только там, где сервер падает/отклоняет.
/// </summary>
public static class CommandValidation
{
  // ── Стабильные идентификаторы правил (§4.2 ТЗ). По ним ссылаются тесты/ревьюеры/отчёты ──
  public const string UbatchGtBatch = "UbatchGtBatch";
  public const string SlotsNonPositive = "SlotsNonPositive";
  public const string PerSlotNonPositive = "PerSlotNonPositive";
  public const string PerSlotExceedsModelCtx = "PerSlotExceedsModelCtx";
  public const string PerSlotCapIneffective = "PerSlotCapIneffective";
  public const string PerSlotLimitIgnoredByMode = "PerSlotLimitIgnoredByMode";
  public const string TotalCtxExceedsModelCtx = "TotalCtxExceedsModelCtx";
  public const string CacheIdleSlotsWithoutRam = "CacheIdleSlotsWithoutRam";
  public const string FitWithSplitModeTensor = "FitWithSplitModeTensor";
  public const string KvTypeNotAllowed = "KvTypeNotAllowed";
  public const string LoadModeNotAllowed = "LoadModeNotAllowed";
  public const string MtpWithoutMtp = "MtpWithoutMtp";
  public const string ExternalMtpHeadWithoutMtp = "ExternalMtpHeadWithoutMtp";
  public const string ExternalMtpHeadTypeUnknown = "ExternalMtpHeadTypeUnknown";
  public const string ManualSplitWithoutDevices = "ManualSplitWithoutDevices";
  public const string InvalidTensorSplit = "InvalidTensorSplit";
  public const string ReasoningEffortUnsupported = "ReasoningEffortUnsupported";
  public const string ReasoningEffortUnknownList = "ReasoningEffortUnknownList";
  public const string ReasoningEffortInvalidValue = "ReasoningEffortInvalidValue";
  public const string ReasonPreserveUnconfirmed = "ReasonPreserveUnconfirmed";
  public const string KvUnifiedOffWithManySlots = "KvUnifiedOffWithManySlots";
  public const string MoeCacheNegative = "MoeCacheNegative";
  public const string FitDisabledByOverrides = "FitDisabledByOverrides";
  public const string RopeScalingNotAllowed = "RopeScalingNotAllowed";
  public const string RopeScaleWithoutCtx = "RopeScaleWithoutCtx";
  public const string RopeScaleWithScalingNone = "RopeScaleWithScalingNone";
  public const string LazyModeWithoutMmap = "LazyModeWithoutMmap";

  /// <summary>Все идентификаторы правил (для тестов и будущего UI).</summary>
  public static IReadOnlyCollection<string> All { get; } = new[]
  {
    UbatchGtBatch, SlotsNonPositive, PerSlotNonPositive, PerSlotExceedsModelCtx,
    PerSlotCapIneffective, PerSlotLimitIgnoredByMode, TotalCtxExceedsModelCtx, CacheIdleSlotsWithoutRam,
    FitWithSplitModeTensor, KvTypeNotAllowed, MtpWithoutMtp, ExternalMtpHeadWithoutMtp,
    ExternalMtpHeadTypeUnknown,
    ManualSplitWithoutDevices,
    InvalidTensorSplit, ReasoningEffortUnsupported, ReasoningEffortUnknownList,
    ReasoningEffortInvalidValue, ReasonPreserveUnconfirmed, KvUnifiedOffWithManySlots,
    LoadModeNotAllowed, LazyModeWithoutMmap,
    MoeCacheNegative, FitDisabledByOverrides,
    RopeScalingNotAllowed, RopeScaleWithoutCtx, RopeScaleWithScalingNone,
  };

  /// <summary>
  /// Каталог правил: id → (severity, краткое описание). Программно доступен для тестов
  /// (тест-таблица «код→severity») и будущего UI. Описания — суть условия, не полные тексты.
  /// </summary>
  public static IReadOnlyDictionary<string, (ValidationSeverity Severity, string Description)> Catalog { get; } =
    new Dictionary<string, (ValidationSeverity, string)>
    {
      [UbatchGtBatch] = (ValidationSeverity.Error, "-ub больше -b"),
      [SlotsNonPositive] = (ValidationSeverity.Error, "явные слоты <= 0 (auto — поле не задано)"),
      [PerSlotNonPositive] = (ValidationSeverity.Error, "лимит на слот <= 0 при заданном"),
      [PerSlotExceedsModelCtx] = (ValidationSeverity.Warning, "лимит на слот > обучающий контекст модели"),
      [PerSlotCapIneffective] = (ValidationSeverity.Warning, "-c и лимит на слот, но лимит > ёмкости пула на слот (каппинг не действует)"),
      [PerSlotLimitIgnoredByMode] = (ValidationSeverity.Info, "лимит на слот задан, но в текущем режиме контекста не эмитируется (--kv-unified-per-slot не передаётся)"),
      [TotalCtxExceedsModelCtx] = (ValidationSeverity.Warning, "-c > обучающий контекст модели (сервер каппит)"),
      [CacheIdleSlotsWithoutRam] = (ValidationSeverity.Warning, "--cache-idle-slots при --cache-ram 0"),
      [FitWithSplitModeTensor] = (ValidationSeverity.Warning, "AUTO (--fit on) + split-mode tensor (сервер отключает --fit, не падает)"),
      [KvTypeNotAllowed] = (ValidationSeverity.Error, "тип KV вне 9 допустимых значений"),
      [MtpWithoutMtp] = (ValidationSeverity.Warning, "MTP включён, но в модели нет MTP/nextn-тензоров"),
      [ExternalMtpHeadWithoutMtp] = (ValidationSeverity.Warning, "внешняя MTP-голова выбрана, но MTP выключен"),
      [ExternalMtpHeadTypeUnknown] = (ValidationSeverity.Warning, "внешняя MTP-голова прикреплена, но её тип (draft-mtp/draft-simple) не определён по заголовку GGUF — --spec-type/--spec-draft-model не сгенерируются"),
      [ManualSplitWithoutDevices] = (ValidationSeverity.Warning, "MANUAL без списка устройств (раскладка не определена)"),
      [InvalidTensorSplit] = (ValidationSeverity.Warning, "число ненулевых пропорций --tensor-split > числу выбранных устройств"),
      [ReasoningEffortUnsupported] = (ValidationSeverity.Warning, "effort выбран, но шаблон его не поддерживает"),
      [ReasoningEffortUnknownList] = (ValidationSeverity.Info, "effort поддерживается, список значений не определён, значение вне серверного набора"),
      [ReasoningEffortInvalidValue] = (ValidationSeverity.Error, "значение effort вне серверного набора"),
      [ReasonPreserveUnconfirmed] = (ValidationSeverity.Warning, "--reasoning-preserve включён, поддержка шаблоном не подтверждена"),
      [KvUnifiedOffWithManySlots] = (ValidationSeverity.Info, "unified KV выключен при >1 слоте (пул делится)"),
      [LoadModeNotAllowed] = (ValidationSeverity.Error, "--load-mode вне 6 допустимых значений"),
      [MoeCacheNegative] = (ValidationSeverity.Error, "--moe-cache-mib < 0 (сервер бросает при разборе аргумента)"),
      [FitDisabledByOverrides] = (ValidationSeverity.Warning, "cpu-moe / n-cpu-moe — пользовательские overrides раскладки: --fit не применится"),
      [RopeScalingNotAllowed] = (ValidationSeverity.Error, "тип RoPE вне {none,linear,yarn} (сервер бросает invalid_argument)"),
      [RopeScaleWithoutCtx] = (ValidationSeverity.Warning, "--rope-scale > 1 без подъёма -c выше orig-ctx: эффекта нет"),
      [RopeScaleWithScalingNone] = (ValidationSeverity.Warning, "--rope-scaling none + --rope-scale: сервер принудительно вернёт freq_scale 1.0"),
      [LazyModeWithoutMmap] = (ValidationSeverity.Warning, "--lazy-mode on без --load-mode mmap (none/mlock/dio): ленивая загрузка не включится"),
    };

  // ── Вход: валидация разрешённого конфига. Порядок проверки фиксирован (детерминизм) ──

  /// <summary>
  /// Валидирует параметры + модель + разрешённый конфиг контекста. Чистая функция: не читает
  /// файлы, не обращается к UI, не имеет состояния. ctx — уже разрешённый конфиг
  /// (p.ContextConfig ?? ContextConfig.FromLegacy), как в CommandWarnings.
  /// </summary>
  public static IReadOnlyList<ValidationMessage> Validate(LlamaServerParams p, GgufInfo? g, ContextConfig ctx)
  {
    var result = new List<ValidationMessage>();
    RuleUbatchGtBatch(p, g, ctx, result);
    RuleSlotsNonPositive(p, g, ctx, result);
    RulePerSlot(p, g, ctx, result);          // PerSlotNonPositive/ExceedsModelCtx/CapIneffective/PerSlotLimitIgnoredByMode
    RuleTotalCtx(p, g, ctx, result);         // TotalCtxExceedsModelCtx
    RuleCacheIdleSlots(p, g, ctx, result);   // CacheIdleSlotsWithoutRam
    RuleFitSplitMode(p, g, ctx, result);     // FitWithSplitModeTensor
    RuleKvTypes(p, g, ctx, result);          // KvTypeNotAllowed
    RuleLoadMode(p, g, ctx, result);         // LoadModeNotAllowed
    RuleLazyMode(p, g, ctx, result);         // LazyModeWithoutMmap
    RuleMtp(p, g, ctx, result);              // MtpWithoutMtp
    RuleExternalMtpHead(p, g, ctx, result);       // ExternalMtpHeadWithoutMtp (L1: голова выбрана, MTP выключен)
    RuleExternalMtpHeadTypeUnknown(p, g, ctx, result); // ExternalMtpHeadTypeUnknown (E3: тип головы не определён)
    RuleManualSplit(p, g, ctx, result);      // ManualSplitWithoutDevices / InvalidTensorSplit
    RuleReasoning(p, g, ctx, result);        // ReasoningEffort* / ReasonPreserve (S3: см. отчёт)
    RuleKvUnifiedOff(p, g, ctx, result);     // KvUnifiedOffWithManySlots
    RuleMoeCache(p, g, ctx, result);         // MoeCacheNegative / FitDisabledByOverrides
    RuleRope(p, g, ctx, result);             // RopeScalingNotAllowed / RopeScaleWithoutCtx / RopeScaleWithScalingNone
    return result;
  }

  // ── Правила: числовые/комбинации ────────────────────────────────────────────────────

  /// <summary>UbatchGtBatch: -ub > -b. Server правит только для embeddings (server.cpp:159-164);
  /// для пользователя это ошибка. Текст — исходный baseline (S2).</summary>
  private static void RuleUbatchGtBatch(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.UBatch > p.Batch)
      out_.Add(new(ValidationSeverity.Error, UbatchGtBatch,
        "ubatch не должен быть больше batch. Уменьши -ub или увеличь -b.", "-ub"));
  }

  /// <summary>SlotsNonPositive: явные слоты <= 0. Server бросает на -np 0 (arg.cpp); auto в модели = null.</summary>
  private static void RuleSlotsNonPositive(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (ctx.Slots is { } s && s <= 0)
      out_.Add(new(ValidationSeverity.Error, SlotsNonPositive,
        $"Число слотов (-np {s}) должно быть положительным: 0 и отрицательные значения не являются числом слотов. Auto — это незаполненное поле слотов, а не число.", "-np"));
  }

  /// <summary>Per-slot правила: PerSlotNonPositive (<=0), PerSlotExceedsModelCtx (> ctx модели),
  /// PerSlotCapIneffective (лимит > ёмкости пула на слот при явном -c).</summary>
  private static void RulePerSlot(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (ctx.PerSlotContextLimit is { } limit)
    {
      if (limit <= 0)
      {
        out_.Add(new(ValidationSeverity.Error, PerSlotNonPositive,
          $"Лимит контекста на слот (--kv-unified-per-slot {limit}) должен быть положительным: 0 и отрицательные значения не задают лимит.", "--kv-unified-per-slot"));
        return; // дальше сравнивать бессмысленно (лимит невалиден)
      }

      if (g is not null && g.ContextLength > 0 && limit > g.ContextLength)
        out_.Add(new(ValidationSeverity.Warning, PerSlotExceedsModelCtx,
          $"Лимит на слот ({limit}) превышает обучающий контекст модели ({g.ContextLength}): сервер каппит контекст слота по n_ctx_train и не упадёт, но токенов больше {g.ContextLength} реально не использовать.", "--kv-unified-per-slot"));

      if (ctx.TotalContext is { } totalCtx)
      {
        long? capacity = EffectivePerSlotCapacity(ctx, totalCtx);
        if (capacity is { } cap && limit > cap)
          out_.Add(new(ValidationSeverity.Warning, PerSlotCapIneffective,
            $"Заданы и -c {totalCtx}, и лимит на слот {limit}, но лимит превышает ёмкость пула на слот ({cap}): каппинг не действует, слоты ограничены {cap}. Увеличь пул (-c) или снизь лимит на слот.", "--kv-unified-per-slot"));
      }

      // B3: лимит на слот задан, но режим контекста не PerSlotLimit → --kv-unified-per-slot не эмитируется
      // (после B1 молча, теперь Info — пользователь переключил режим, а сохранённый лимит остался).
      if (ctx.Mode != ContextMode.PerSlotLimit)
        out_.Add(new(ValidationSeverity.Info, PerSlotLimitIgnoredByMode,
          $"Лимит на слот ({limit}) сохранён, но в режиме «{ModeName(ctx.Mode)}» не используется — --kv-unified-per-slot не передаётся серверу (пул определяет -c или модель). Измени режим на «Лимит на слот», если нужен именно лимит на слот.", "--kv-unified-per-slot"));
    }
  }

  /// <summary>Человеко-читаемое имя режима контекста (аналог подписей в VM, MainViewModel.cs:288).
  //  Только для текста правила — источник истины по эмиссии остаётся в билдере.</summary>
  private static string ModeName(ContextMode mode) => mode switch
  {
    ContextMode.TotalPool => "Общий пул",
    ContextMode.PerSlotLimit => "Лимит на слот",
    ContextMode.ModelDefault => "По умолчанию модели",
    _ => mode.ToString(),
  };

  /// <summary>Эффективная ёмкость пула на слот (server-context.cpp / src/llama-context.cpp:425-438):
  /// unified ON → весь пул; unified OFF → пул/слоты. Если состояние неоднозначно → null
  /// (не кричим — без ложных срабатываний).</summary>
  private static long? EffectivePerSlotCapacity(ContextConfig ctx, long totalCtx)
  {
    bool unifiedOn = ctx.UnifiedKv switch
    {
      TriStateFlag.On => true,
      TriStateFlag.Off => false,
      // Default: auto-слоты (null) → сервер сам включает unified (server.cpp:169-172); явные слоты → нет.
      _ => ctx.Slots == null,
    };
    if (unifiedOn) return totalCtx;
    if (ctx.Slots is { } slots && slots > 0) return totalCtx / slots;
    return null;
  }

  /// <summary>TotalCtxExceedsModelCtx: -c > ctx модели. Server каппит (n_ctx_slot), не падает → Warning.</summary>
  private static void RuleTotalCtx(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (g is not null && ctx.TotalContext is { } totalCtx && g.ContextLength > 0 && totalCtx > g.ContextLength)
      out_.Add(new(ValidationSeverity.Warning, TotalCtxExceedsModelCtx,
        $"Контекст (-c {totalCtx}) превышает обучающий контекст модели ({g.ContextLength}): сервер каппит контекст слота и запустится, но реально использовать только {g.ContextLength} токенов.", "-c"));
  }

  /// <summary>CacheIdleSlotsWithoutRam: --cache-idle-slots при --cache-ram 0. Server отключает
  /// idle-slots («requires cache-ram», server-context.cpp:1561-1564). Только ровно 0; -1 (no limit) не триггерит.</summary>
  private static void RuleCacheIdleSlots(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (ctx.CacheIdleSlots == TriStateFlag.On && ctx.CacheRam is 0)
      out_.Add(new(ValidationSeverity.Warning, CacheIdleSlotsWithoutRam,
        "--cache-idle-slots запрашивается, но --cache-ram 0 отключает RAM-кэш. Серверу не во что сохранять слоты («requires cache-ram») — либо поднимите -cram, либо уберите -c 0.", "--cache-idle-slots"));
  }

  /// <summary>FitWithSplitModeTensor: AUTO (--fit on) + split-mode tensor. Server НЕ падает
  /// — llama_params_fit молча отключён (fit.cpp:264-265 throw, 975-976 catch→LOG_WRN).
  /// MANUAL+tensor не проверяется (там ModeIndex!=0 → --fit off — безопасно).</summary>
  private static void RuleFitSplitMode(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.ModeIndex == 0 && string.Equals(p.SplitMode, "tensor", StringComparison.OrdinalIgnoreCase))
      out_.Add(new(ValidationSeverity.Warning, FitWithSplitModeTensor,
        "AUTO (--fit on) + split-mode tensor: сервер не упадёт — llama_params_fit молча отключён (exception перехвачен в warning, fit.cpp:264-265, 975-976). Авто-подбор -ngl/контекста отключён; в логе: failed to fit params to free device memory: llama_params_fit is not implemented for SPLIT_MODE_TENSOR, abort. Переключись на MANUAL или выбери иной split-mode (layer/row/none).", "--split-mode"));
  }

  /// <summary>KvTypeNotAllowed: тип KV вне 9 допустимых (arg.cpp:304-314; server бросает).
  /// KvK/KvV — всегда; DraftK/DraftV — только при активном MTP (иначе не эмитируются → без ложных срабатываний).</summary>
  private static void RuleKvTypes(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (!KvCacheTypes.IsAllowed(p.KvK))
      out_.Add(new(ValidationSeverity.Error, KvTypeNotAllowed,
        $"Тип KV для K ({p.KvK}) вне допустимого набора (f32, f16, bf16, q8_0, q4_0, q4_1, iq4_nl, q5_0, q5_1): сервер отклонит команду.", "-ctk"));
    if (!KvCacheTypes.IsAllowed(p.KvV))
      out_.Add(new(ValidationSeverity.Error, KvTypeNotAllowed,
        $"Тип KV для V ({p.KvV}) вне допустимого набора (f32, f16, bf16, q8_0, q4_0, q4_1, iq4_nl, q5_0, q5_1): сервер отклонит команду.", "-ctv"));

    if (p.MtpAvailable && p.MtpChecked && g is { HasMtp: true })
    {
      if (!KvCacheTypes.IsAllowed(p.DraftK))
        out_.Add(new(ValidationSeverity.Error, KvTypeNotAllowed,
          $"Тип KV для K-черновика ({p.DraftK}) вне допустимого набора (f32, f16, bf16, q8_0, q4_0, q4_1, iq4_nl, q5_0, q5_1): сервер отклонит команду.", "--spec-draft-type-k"));
      if (!KvCacheTypes.IsAllowed(p.DraftV))
        out_.Add(new(ValidationSeverity.Error, KvTypeNotAllowed,
          $"Тип KV для V-черновика ({p.DraftV}) вне допустимого набора (f32, f16, bf16, q8_0, q4_0, q4_1, iq4_nl, q5_0, q5_1): сервер отклонит команду.", "--spec-draft-type-v"));
    }
  }

  /// <summary>LoadModeNotAllowed: --load-mode вне 6 допустимых значений
  // (auto, none, mmap, mlock, mmap+mlock, dio; common/arg.cpp:2642-2660; сервер отклоняет).
  // UI не пропустит списком, правило — защита от прямых параметров.</summary>
  private static void RuleLoadMode(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (!string.IsNullOrEmpty(p.LoadMode) && !LoadModeAllowed.Contains(p.LoadMode))
      out_.Add(new(ValidationSeverity.Error, LoadModeNotAllowed,
        $"--load-mode ({p.LoadMode}) вне допустимого набора (auto, none, mmap, mlock, mmap+mlock, dio): сервер отклонит команду.", "--load-mode"));
  }

  /// <summary>LazyModeWithoutMmap: --lazy-mode on требует mmap, но --load-mode его не даёт
  // (none/mlock/dio — common/arg.cpp:2675; эмбеддинг-слой читается лениво только при mmap).
  // Warning: сервер запустится, но --lazy-mode on проигнорируется → ленивого чтения нет.
  // Пустой --load-mode = серверный дефолт (auto) = mmap → предупреждения нет.</summary>
  private static void RuleLazyMode(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (LazyModeLacksMmap(p.LazyMode, p.LoadMode))
      out_.Add(new(ValidationSeverity.Warning, LazyModeWithoutMmap,
        $"--lazy-mode on требует загрузки с mmap, но --load-mode ({p.LoadMode}) его не даёт (none/mlock/dio): ленивое чтение крупнотензорного эмбеддинг-слоя не включится. Поставь --load-mode mmap (или mmap+mlock), либо убери --lazy-mode on.", "--lazy-mode"));
  }

  /// <summary>Предикат для LazyModeWithoutMmap. --lazy-mode on (без учёта регистра) + пустой
  // --load-mode = серверный дефолт (auto) = mmap, предупреждения нет; иначе, если --load-mode
  // не содержит "mmap" (none/mlock/dio), mmap нет — предупреждение.</summary>
  internal static bool LazyModeLacksMmap(string lazyMode, string loadMode)
  {
    if (!string.Equals(lazyMode, "on", StringComparison.OrdinalIgnoreCase))
      return false;
    if (string.IsNullOrEmpty(loadMode))
      return false; // серверный дефолт (auto) = mmap
    return !loadMode.Contains("mmap", StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>Серверный допустимый набор значений --load-mode (arg.cpp:2642-2660).</summary>
  internal static readonly IReadOnlySet<string> LoadModeAllowed = new HashSet<string>(StringComparer.Ordinal)
  {
    "auto", "none", "mmap", "mlock", "mmap+mlock", "dio",
  };

  /// <summary>MtpWithoutMtp: MTP включён пользователем, но в модели нет MTP/nextn-тензоров.
  /// Флаг бесполезен (builder и так не эмитит MTP без g.HasMtp). В реальном приложении VM гасит
  /// MtpChecked по g.HasMtp; правило — защита от прямых параметров.</summary>
  private static void RuleMtp(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    // Внешняя голова (standalone draft) работает и без встроенной MTP — это штатный сценарий,
    // поэтому при выбранной голове предупреждение не даём (иначе ложно билим бы на модели без MTP).
    if (p.MtpChecked && g is not null && !g.HasMtp && p.SelectedExternalMtpHead == null)
      out_.Add(new(ValidationSeverity.Warning, MtpWithoutMtp,
        "MTP включён, но в модели нет MTP/nextn-тензоров: --spec-type draft-mtp не будет сгенерирован (флаг бесполезен). Отключи MTP, выбери модель с MTP или укажи внешнюю голову.", "--spec-type"));
  }

  /// <summary>ExternalMtpHeadWithoutMtp (F3): выбрана внешняя голова, но MTP выключен — черновик не
  /// эмитится. Warning: пользователь, скорее всего, забыл включить MTP. Тип головы (draft-mtp /
  /// draft-simple) здесь не называется — он определяется по заголовку выбранной головы.</summary>
  private static void RuleExternalMtpHead(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.SelectedExternalMtpHead != null && !p.MtpChecked)
      out_.Add(new(ValidationSeverity.Warning, ExternalMtpHeadWithoutMtp,
        "Внешняя MTP-голова выбрана, но MTP выключен: --spec-type и --spec-draft-model не будут сгенерированы. Включи MTP, чтобы черновик работал.", "--spec-draft-model"));
  }

  /// <summary>ExternalMtpHeadTypeUnknown (F3): выбрана внешняя голова с типом Unknown (заголовок GGUF
  /// не прочитался) — builder не эмитит --spec-type/--spec-draft-model, голова не будет использована.
  /// Для MTP-голов (есть blk.&lt;last&gt;.nextn.eh_proj.weight) используется draft-mtp
  /// (+ --spec-draft-type-k/-v), для остальных — draft-simple.</summary>
  private static void RuleExternalMtpHeadTypeUnknown(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.SelectedExternalMtpHead is { Kind: ExternalMtpHeadKind.Unknown })
      out_.Add(new(ValidationSeverity.Warning, ExternalMtpHeadTypeUnknown,
        "Внешняя MTP-голова прикреплена, но её тип (draft-mtp/draft-simple) не определён по заголовку GGUF: --spec-type и --spec-draft-model не сгенерируются — голова не будет использована. Для MTP-голов (есть blk.<last>.nextn.eh_proj.weight) используется draft-mtp (+ --spec-draft-type-k/-v), для остальных — draft-simple. Проверьте файл головы.", "--spec-type"));
  }

  /// <summary>MANUAL-раскладка: ManualSplitWithoutDevices (нет устройств) / InvalidTensorSplit
  /// (ненулевых пропорций больше, чем выбранных устройств). arg.cpp:2845-2865 (пропорции на устройство).</summary>
  private static void RuleManualSplit(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.ModeIndex != 1) return;

    var devices = FitTargets.ParseDevices(p.DevicesText);
    if (devices.Count == 0)
    {
      out_.Add(new(ValidationSeverity.Warning, ManualSplitWithoutDevices,
        "MANUAL-режим без списка устройств (--device пуст): раскладка -ngl/--tensor-split не определена. Укажи устройства (например CUDA0,CUDA1) или переключись на AUTO.", "--device"));
      return;
    }

    // --tensor-split эмитируется, только если split-mode != none и есть ненулевые пропорции.
    if (!string.Equals(p.SplitMode, "none", StringComparison.OrdinalIgnoreCase))
    {
      int nonzero = (p.Split0 > 0 ? 1 : 0) + (p.Split1 > 0 ? 1 : 0);
      if (nonzero > 0 && nonzero > devices.Count)
        out_.Add(new(ValidationSeverity.Warning, InvalidTensorSplit,
          $"Ненулевых пропорций --tensor-split ({nonzero}) больше, чем выбранных устройств ({devices.Count}): раскладка не соответствует намерению. Пропорции задаются на каждое устройство — уменьши число ненулевых пропорций или добавь устройства.", "--tensor-split"));
    }
  }

  /// <summary>Reasoning-правила (13–16). В S3 пользовательских параметров effort/preserve нет
  /// (LlamaServerParams) и нет модель-вердиктов способностей (S04/S05), поэтому публичный вход
  /// их не срабатывает — консервативно, без выдуманных вердиктов. Логика условий вынесена в
  /// чистые предикаты (ниже) и unit-тестируема синтетикой; end-to-end подключение ждёт S04/S05/S09.</summary>
  private static void RuleReasoning(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    // В S3 входные (user effort/preserve + capability-вердикты) отсутствуют в модели данных —
    // правила зарегистрированы, но не срабатывают. См. отчёт S03 и план §5.
  }

  /// <summary>KvUnifiedOffWithManySlots: unified KV выключен при >1 слоте (пул делится на слоты,
  /// src/llama-context.cpp:425-438). Info — пояснение, не ошибка.</summary>
  private static void RuleKvUnifiedOff(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (ctx.UnifiedKv == TriStateFlag.Off && ctx.Slots is { } slots && slots > 1)
      out_.Add(new(ValidationSeverity.Info, KvUnifiedOffWithManySlots,
        $"Unified KV выключен при {slots} слотах: общий пул контекста делится между слотами (каждый получает лишь часть). Для одного coding-agent обычно быстрее/предсказуемее -np 1 или включённый unified.", "--no-kv-unified"));
  }

  /// <summary>MoeCacheNegative: --moe-cache-mib < 0. Server бросает при разборе аргумента
  /// (arg.cpp:2728-2736: value < 0 → exception, перехвачен → abort) → Error.</summary>
  private static void RuleMoeCache(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    if (p.MoeCacheMiB is { } mib && mib < 0)
      out_.Add(new(ValidationSeverity.Error, MoeCacheNegative,
        $"Размер кэша MoE-экспертов (--moe-cache-mib {mib}) должен быть неотрицательным: отрицательные значения не задают размер кэша. Поставьте 0 (без лимита) или положительное число в MiB.", "--moe-cache-mib"));

    // cpu-moe / n-cpu-moe — пользовательские overrides раскладки MoE. Включение кэша MoE в CPU
    // отключает pipeline parallelism (src/llama-context.cpp:580-586), а --fit полагает на
    // авто-раскладку → при overrides fit молча отключается (fit.cpp:565-566, 975-977). Warning.
    if (p.CpuMoe == true || p.NCpuMoe is { })
      out_.Add(new(ValidationSeverity.Warning, FitDisabledByOverrides,
        "--fit не применится: заданы пользовательские overrides раскладки (cpu-moe / n-cpu-moe). Авто-подбор -ngl/контекста отключён (кэш MoE в CPU отключает pipeline parallelism). Уберите overrides или переключитесь на ручной -ngl в MANUAL.", "--cpu-moe"));
  }

  /// <summary>Серверный набор типов масштабирование RoPE (help --rope-scaling): none, linear, yarn.</summary>
  internal static IReadOnlySet<string> RopeScalingAllowed { get; } =
    new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "none", "linear", "yarn" };

  /// <summary>Чистое правило: тип масштабирование из допустимого набора (none/linear/yarn).</summary>
  internal static bool RopeScalingAllowedValue(string type) => RopeScalingAllowed.Contains(type);

  /// <summary>RopeScaleWithoutCtx: scale > 1, но -c не поднят выше orig-ctx (Context < scale × orig-ctx).
  ///  --rope-scale меняет только частоты RoPE; дополнительные токены появятся лишь при поднятом -c.</summary>
  internal static bool RopeScaleWithoutCtxWarning(double scale, int context, int yarnOrigCtx)
    => scale > 1 && yarnOrigCtx > 0 && context < scale * yarnOrigCtx;

  /// <summary>RopeScaleWithScalingNone: --rope-scaling none + --rope-scale. Server вернёт freq_scale 1.0.</summary>
  internal static bool RopeScaleWithScalingNoneWarning(string scaling, double? scale)
    => string.Equals(scaling, "none", StringComparison.OrdinalIgnoreCase) && scale is { };

  private static string Num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

  /// <summary>m-6: эффективный общий пул контекста, который реально использует сервер, а не сырой
  // -c из UI. ModelDefault — из модели (g.ContextLength; arg.cpp: n_ctx_slot = context_length),
  // TotalPool — явный -c (ctx.TotalContext), PerSlotLimit — Slots × лимит на слот
  // (ComputedTotalContext, server.cpp:136-143). 0, если данных недостаточно (как раньше
  // плоский p.Context по умолчанию = 0 — «нечего сравнивать»).</summary>
  private static int EffectiveTotalContext(ContextConfig ctx, GgufInfo? g)
    => ctx.Mode switch
    {
      ContextMode.ModelDefault => g?.ContextLength is long len ? (int)len : 0,
      ContextMode.PerSlotLimit => ctx.ComputedTotalContext is long c ? (int)c : (ctx.TotalContext ?? 0),
      _ => ctx.TotalContext ?? 0,
    };

  /// <summary>RoPE / YaRN (common/arg.cpp:2285-2348): недопустимый тип (Error), none + масштаб (Warning),
  ///  масштаб без подъёма -c (Warning). Порядок — после MoeCache, детерминизм сохранён.</summary>
  private static void RuleRope(LlamaServerParams p, GgufInfo? g, ContextConfig ctx, List<ValidationMessage> out_)
  {
    // Нейтральный пустой тип — не валидируем (сервер берёт из GGUF/дефолт linear).
    if (!string.IsNullOrEmpty(p.RopeScaling) && !RopeScalingAllowedValue(p.RopeScaling))
      out_.Add(new(ValidationSeverity.Error, RopeScalingNotAllowed,
        $"Тип масштабирование RoPE ({p.RopeScaling}) не из допустимого набора (none, linear, yarn): сервер отклонит команду (invalid_argument).", "--rope-scaling"));

    if (RopeScaleWithScalingNoneWarning(p.RopeScaling, p.RopeScale))
      out_.Add(new(ValidationSeverity.Warning, RopeScaleWithScalingNone,
        $"--rope-scaling none + --rope-scale {Num(p.RopeScale ?? 0)}: сервер принудительно вернёт freq_scale = 1.0 — реального масштабирования не будет. Выберите иной тип (linear/yarn) или уберите --rope-scale.", "--rope-scale"));

    // m-6: берём эффективный общий пул из ContextConfig (ctx.Mode), а не плоский p.Context.
    // Для ModelDefault сервер берёт контекст из модели (arg.cpp: n_ctx = n_ctx_slot = context_length),
    // -c из UI игнорируется → предупреждение по сырому -c 8192 при модели с ctx 131072 было бы
    // ложным. TotalPool — явный -c, PerSlotLimit — Slots × лимит на слот (server.cpp ComputedTotalContext).
    int totalContext = EffectiveTotalContext(ctx, g);
    if (RopeScaleWithoutCtxWarning(p.RopeScale ?? 0, totalContext, p.YarnOrigCtx))
      out_.Add(new(ValidationSeverity.Warning, RopeScaleWithoutCtx,
        $"--rope-scale {Num(p.RopeScale ?? 0)} без подъёма -c: контекст (-c {totalContext}) ниже scale × orig-ctx ({Num((p.RopeScale ?? 0) * p.YarnOrigCtx)}). --rope-scale меняет только частоты RoPE; дополнительные токены появятся лишь при -c ≈ scale × orig-ctx. Поднимите -c.", "--rope-scale"));
  }

  // ── Reasoning-предикаты (чистые, unit-тестируемые; S3: end-to-end после S04/S05/S09) ──
  // Вводятся как internal + InternalsVisibleTo: тесты проверяют логику условий синтетикой,
  // без WPF и без реального GGUF. Публичный Validate в S3 их не вызывает (нет входных).

  /// <summary>Серверный набор значений effort (CONTEXT §2): default/minimal/low/medium/high/xhigh/max.</summary>
  internal static IReadOnlySet<string> ServerEffortSet { get; } =
    new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { "default", "minimal", "low", "medium", "high", "xhigh", "max" };

  /// <summary>ReasoningEffortUnsupported: effort выбран, но шаблон его не поддерживает (caps.cpp
  /// supports_reasoning_effort). В S3 capability-вердикт отсутствует → входной supported = true
  /// (не утверждаем «не поддерживается» без данных — без выдуманного вердикта).</summary>
  internal static bool EffortUnsupported(bool userEffortSelected, bool templateSupportsEffort)
    => userEffortSelected && !templateSupportsEffort;

  /// <summary>ReasoningEffortUnknownList: effort поддерживается, но список значений не определён,
  /// и выбранное значение не из серверного набора (CONTEXT §4.4 gpt-oss-20b). Info — не блокируем.</summary>
  internal static bool EffortUnknownListValue(bool templateSupportsEffort, bool valueListDefined, string userEffortValue)
    => templateSupportsEffort && !valueListDefined && !ServerEffortSet.Contains(userEffortValue);

  /// <summary>ReasoningEffortInvalidValue: значение вне серверного набора (help --reasoning-effort). Error.</summary>
  internal static bool EffortInvalidValue(string userEffortValue)
    => !ServerEffortSet.Contains(userEffortValue);

  /// <summary>ReasonPreserveUnconfirmed: --reasoning-preserve включён, а поддержка шаблоном не
  /// подтверждена (help: «compatible with certain templates having 'supports_preserve_reasoning'»). Warning.</summary>
  internal static bool PreserveUnconfirmed(bool preserveEnabled, bool templateSupportsPreserve)
    => preserveEnabled && !templateSupportsPreserve;
}
