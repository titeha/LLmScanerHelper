namespace LlmScanHelper.Models.Command;

/// <summary>
/// Режим задания контекста: какой именно параметр эмитирует сервер.
///   TotalPool — явный общий пул (-c); PerSlotLimit — лимит на слот (--kv-unified-per-slot);
///   ModelDefault — ни тот, ни другого (сервер берёт контекст из модели, -c не эмитируется).
/// Основание (REШЕНИЕ Q1): enum даёт валидацию и тестируемость без WPF; подписи — только в UI.Common (S9).
/// </summary>
public enum ContextMode { TotalPool, PerSlotLimit, ModelDefault }

/// <summary>
/// Трехпозиционный переключатель для флагов «включить / выключить / по умолчанию».
///   On  → эмитируется прямой флаг (например --kv-unified);
///   Off → эмитируется отрицание (например --no-kv-unified);
///   Default → флаг не эмитируется, решение оставляет серверу.
/// Основание (REШЕНИЕ Q1): не строки и не bool? — иначе теряется семантика «по умолчанию».
/// </summary>
public enum TriStateFlag { On, Off, Default }

/// <summary>
/// Модель «контекст / слоты / unified KV» для эмиссии флагов сервера (S2).
/// Чистые данные: без знания о GGUF, без UI, без эмиссии (эмитирует LlamaServerCommandBuilder).
/// Поля: Slots — число слотов (null = auto, тогда -np не эмитируется); UnifiedKv — tri-state;
/// Mode — как задаётся контекст; TotalContext — общий пул (-c); PerSlotContextLimit — лимит на слот.
/// Computeds вычисляемые, а не хранимые: ComputedTotalContext = Slots * PerSlotContextLimit
/// для режима PerSlotLimit (ровно формула из tools/server/server.cpp:136-143). Отдельного поля «вычисляемый пул» нет.
/// </summary>
public sealed record ContextConfig
{
  /// <summary>Число слотов (>=1). null = auto — сервер сам ставит -np и включает unified KV (§3.1).</summary>
  public int? Slots { get; init; }

  /// <summary>Единый KV-буфер: On → --kv-unified, Off → --no-kv-unified, Default → не эмитировать.</summary>
  public TriStateFlag UnifiedKv { get; init; } = TriStateFlag.Default;

  /// <summary>Как задаётся контекст (см. <see cref="ContextMode"/>).</summary>
  public ContextMode Mode { get; init; } = ContextMode.TotalPool;

  /// <summary>Общий пул контекста (-c). Null — не задавать. В режиме PerSlotLimit — только явный запрос -c.</summary>
  public int? TotalContext { get; init; }

  /// <summary>Лимит контекста на параллельный слот (--kv-unified-per-slot). <=0 — не задавать.</summary>
  public int? PerSlotContextLimit { get; init; }

  /// <summary>Максимальный размер KV-кэша в MiB (-cram). Null — не эмитировать (дефолт сервера 8192).</summary>
  public int? CacheRam { get; init; }

  /// <summary>Сохранять простаивающие слоты в prompt cache (tri-state, как <see cref="UnifiedKv"/>).</summary>
  public TriStateFlag CacheIdleSlots { get; init; } = TriStateFlag.Default;

  /// <summary>Выгрузка KV-кэша на CPU (tri-state, как <see cref="UnifiedKv"/>).</summary>
  public TriStateFlag KvOffload { get; init; } = TriStateFlag.Default;

  /// <summary>Максимум контекстных чекпоинтов на слот (-ctx-checkpoints). Null — не эмитировать.</summary>
  public int? CtxCheckpoints { get; init; }

  /// <summary>Минимальный шаг между чекпоинтами в токенах (-checkpoint-min-step). Null — не эмитировать.</summary>
  public int? CheckpointMinStep { get; init; }

  /// <summary>
  /// Вычисляемый общий пул для режима PerSlotLimit: Slots * PerSlotContextLimit (tools/server/server.cpp:136-143).
  /// Вычисляется в long, чтобы большие Slots/лимиты не давали переполнения (см. задачу Critic C).
  /// Для других режимов или недостающих данных — null.
  /// </summary>
  public long? ComputedTotalContext =>
    Mode == ContextMode.PerSlotLimit && Slots is { } s && PerSlotContextLimit is { } l && s > 0 && l > 0
      ? (long) s * l
      : null;

  /// <summary>
  /// Выводит конфиг из плоских полей параметров для обратной совместимости:
  /// явный общий пул (-c) и слоты как есть, UnifiedKv по умолчанию. Именно это давал baseline
  /// («всегда эмитируем -c и -np»), поэтому дефолтный LlamaServerParams воспроизводит старую строку.
  /// </summary>
  public static ContextConfig FromLegacy(int slots, int totalContext) => new()
  {
    Slots = slots > 0 ? slots : (int?)null,
    UnifiedKv = TriStateFlag.Default,
    Mode = ContextMode.TotalPool,
    TotalContext = totalContext,
  };
}
