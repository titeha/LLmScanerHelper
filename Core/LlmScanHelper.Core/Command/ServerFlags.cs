namespace LlmScanHelper.Models.Command
{
  /// <summary>
  /// Имена флагов llama-server, которые проект эмитит или начнёт эмитировать.
  /// Единственный источник значений — вывод `llama-server --help`, 1.0.0 / build 12359 / commit b1b770d90;
  /// каждое значение скопировано побайтово (включая дефисы). Длинное имя и короткий алиас —
  /// отдельные константы, чтобы S2 эмитил флаги, не дублируя строковые литералы в коде.
  /// </summary>
  public static class ServerFlags
  {
    // ── Модель и сервер ────────────────────────────────────────────────
    /// <summary>Путь к модели (проект эмитит короткий алиас -m).</summary>
    public const string Model = "--model";
    /// <summary>Короткий алиас --model.</summary>
    public const string ModelShort = "-m";
    /// <summary>Алиас модели для API.</summary>
    public const string Alias = "--alias";
    /// <summary>Путь к мультимодальному проектору.</summary>
    public const string Mmproj = "--mmproj";
    /// <summary>Способ загрузки весов {auto,none,mmap,mlock,mmap+mlock,dio} (`common/arg.cpp:2654-2667`).</summary>
    public const string LoadMode = "--load-mode";
    /// <summary>Ленивое чтение крупных тензоров {on,auto,off}, требует mmap (`common/arg.cpp:2673-2685`).</summary>
    public const string LazyMode = "--lazy-mode";
    /// <summary>Адрес прослушивания.</summary>
    public const string Host = "--host";
    /// <summary>Порт прослушивания (default: 8080).</summary>
    public const string Port = "--port";
    /// <summary>Таймаут чтения/записи в секундах.</summary>
    public const string Timeout = "--timeout";
    /// <summary>Интервал SSE ping в секундах (-1 = disabled, default: 30).</summary>
    public const string SsePingInterval = "--sse-ping-interval";

    // ── Контекст и слоты ───────────────────────────────────────────────
    /// <summary>Размер контекста (default: 0, 0 = loaded from model).</summary>
    public const string CtxSize = "--ctx-size";
    /// <summary>Короткий алиас --ctx-size.</summary>
    public const string CtxSizeShort = "-c";
    /// <summary>Число слотов сервера (default: -1, -1 = auto).</summary>
    public const string Parallel = "--parallel";
    /// <summary>Короткий алиас --parallel.</summary>
    public const string ParallelShort = "-np";
    /// <summary>Единый KV-буфер на все последовательности.</summary>
    public const string KvUnified = "--kv-unified";
    /// <summary>Короткий алиас --kv-unified.</summary>
    public const string KvUnifiedShort = "-kvu";
    /// <summary>Отрицание --kv-unified.</summary>
    public const string NoKvUnified = "--no-kv-unified";
    /// <summary>Короткий алиас --no-kv-unified.</summary>
    public const string NoKvUnifiedShort = "-no-kvu";
    /// <summary>Лимит контекста на параллельный слот.</summary>
    public const string KvUnifiedPerSlot = "--kv-unified-per-slot";
    /// <summary>Максимальный размер кэша в MiB (default: 8192).</summary>
    public const string CacheRam = "--cache-ram";
    /// <summary>Короткий алиас --cache-ram.</summary>
    public const string CacheRamShort = "-cram";
    /// <summary>Сохранять простаивающие слоты в prompt cache.</summary>
    public const string CacheIdleSlots = "--cache-idle-slots";
    /// <summary>Отрицание --cache-idle-slots.</summary>
    public const string NoCacheIdleSlots = "--no-cache-idle-slots";
    /// <summary>Выгрузка KV-кэша.</summary>
    public const string KvOffload = "--kv-offload";
    /// <summary>Короткий алиас --kv-offload.</summary>
    public const string KvOffloadShort = "-kvo";
    /// <summary>Отрицание --kv-offload.</summary>
    public const string NoKvOffload = "--no-kv-offload";
    /// <summary>Короткий алиас --no-kv-offload.</summary>
    public const string NoKvOffloadShort = "-nkvo";
    /// <summary>Выгрузка хост-операций (эмбеддинги/output_norm) на GPU.
    /// common/arg.cpp:2931-2935; дефолт llama.cpp — включено.</summary>
    public const string OpOffload = "--op-offload";
    /// <summary>Отрицание --op-offload.</summary>
    public const string NoOpOffload = "--no-op-offload";
    /// <summary>Максимум контекстных чекпоинтов на слот (default: 32).</summary>
    public const string CtxCheckpoints = "--ctx-checkpoints";
    /// <summary>Короткий алиас --ctx-checkpoints.</summary>
    public const string CtxCheckpointsShort = "-ctxcp";
    /// <summary>Синоним --ctx-checkpoints.</summary>
    public const string SwaCheckpoints = "--swa-checkpoints";
    /// <summary>Минимальный шаг между чекпоинтами в токенах (default: 8192).</summary>
    public const string CheckpointMinStep = "--checkpoint-min-step";
    /// <summary>Короткий алиас --checkpoint-min-step.</summary>
    public const string CheckpointMinStepShort = "-cms";
    /// <summary>Размер GPU-кэша в MiB для MoE-экспертов в CPU (default: из модели).
    //  common/arg.cpp:2740-2745; value < 0 → исключение. Для MoE-экспертов в CPU (см. CpuMoe/NCpuMoe).</summary>
    public const string MoeCacheMiB = "--moe-cache-mib";
    /// <summary>Все MoE-эксперты в CPU. common/arg.cpp:2723.</summary>
    public const string CpuMoe = "--cpu-moe";
    /// <summary>Только первые N слоёв MoE-экспертов в CPU. common/arg.cpp:2730.</summary>
    public const string NCpuMoe = "--n-cpu-moe";

    // ── RoPE / YaRN ────────────────────────────────────────────────────
    /// <summary>Тип масштабирование RoPE {none,linear,yarn}. common/arg.cpp:2306-2314.
    /// Без CLI — из GGUF, а если и там нет — linear (src/llama-model.cpp:1571-1574).</summary>
    public const string RopeScaling = "--rope-scaling";
    /// <summary>Масштаб RoPE: rope_freq_scale = 1/N («расширяет контекст в N раз»). Не меняет тип.
    /// common/arg.cpp:2316-2322. При заданном масштабе без явного типа эмитится --rope-scaling yarn.</summary>
    public const string RopeScale = "--rope-scale";
    /// <summary>«Истинный» обучающий контекст для YaRN (default: из модели). common/arg.cpp:2337-2343.
    /// --rope-scale не поднимает -c: токенов больше не станет, пока -c не поднят (-c ≈ N × orig-ctx).</summary>
    public const string YarnOrigCtx = "--yarn-orig-ctx";
    /// <summary>Доля экстраполяции для YaRN (0 = вся коррекция интерполяцией). common/arg.cpp:2344-2350.</summary>
    public const string YarnExtFactor = "--yarn-ext-factor";
    /// <summary>Масштаб magnitud'а внимания (mscale) для YaRN. common/arg.cpp:2351-2357.</summary>
    public const string YarnAttnFactor = "--yarn-attn-factor";
    /// <summary>Граница «медленных» размерностей коррекции YaRN. common/arg.cpp:2358-2363.</summary>
    public const string YarnBetaSlow = "--yarn-beta-slow";
    /// <summary>Граница «быстрых» размерностей коррекции YaRN. common/arg.cpp:2365-2371.</summary>
    public const string YarnBetaFast = "--yarn-beta-fast";

    // ── Типы KV-кэша ───────────────────────────────────────────────────
    /// <summary>Тип KV-кэша для K (допустимые значения — KvCacheTypes.Allowed).</summary>
    public const string CacheTypeK = "--cache-type-k";
    /// <summary>Короткий алиас --cache-type-k.</summary>
    public const string CacheTypeKShort = "-ctk";
    /// <summary>Тип KV-кэша для V.</summary>
    public const string CacheTypeV = "--cache-type-v";
    /// <summary>Короткий алиас --cache-type-v.</summary>
    public const string CacheTypeVShort = "-ctv";

    // ── Устройства и раскладка ─────────────────────────────────────────
    /// <summary>Список устройств для offload (none = don't offload).</summary>
    public const string Device = "--device";
    /// <summary>Короткий алиас --device.</summary>
    public const string DeviceShort = "-dev";
    /// <summary>Вывести список доступных устройств и выйти.</summary>
    public const string ListDevices = "--list-devices";
    /// <summary>Максимум слоёв в VRAM.</summary>
    public const string GpuLayers = "--gpu-layers";
    /// <summary>Короткий алиас --gpu-layers.</summary>
    public const string GpuLayersShort = "-ngl";
    /// <summary>Режим раскладки {none,layer,row,tensor}.</summary>
    public const string SplitMode = "--split-mode";
    /// <summary>Короткий алиас --split-mode.</summary>
    public const string SplitModeShort = "-sm";
    /// <summary>Пропорции offload по GPU (не слои).</summary>
    public const string TensorSplit = "--tensor-split";
    /// <summary>Короткий алиас --tensor-split.</summary>
    public const string TensorSplitShort = "-ts";
    /// <summary>Подбор параметров под память устройств (default: on).</summary>
    public const string Fit = "--fit";
    /// <summary>Короткий алиас --fit.</summary>
    public const string FitShort = "-fit";
    /// <summary>Целевой запас на устройство для --fit (default: 1024).</summary>
    public const string FitTarget = "--fit-target";
    /// <summary>Короткий алиас --fit-target.</summary>
    public const string FitTargetShort = "-fitt";
    /// <summary>Минимальный ctx для --fit (default: 4096).</summary>
    public const string FitCtx = "--fit-ctx";
    /// <summary>Короткий алиас --fit-ctx.</summary>
    public const string FitCtxShort = "-fitc";
    /// <summary>Flash Attention (default: auto).</summary>
    public const string FlashAttn = "--flash-attn";
    /// <summary>Короткий алиас --flash-attn.</summary>
    public const string FlashAttnShort = "-fa";

    // ── Батчи и потоки ─────────────────────────────────────────────────
    /// <summary>Логический максимум батча.</summary>
    public const string BatchSize = "--batch-size";
    /// <summary>Короткий алиас --batch-size.</summary>
    public const string BatchSizeShort = "-b";
    /// <summary>Физический максимум батча.</summary>
    public const string UBatchSize = "--ubatch-size";
    /// <summary>Короткий алиас --ubatch-size.</summary>
    public const string UBatchSizeShort = "-ub";
    /// <summary>Число CPU-потоков на генерацию.</summary>
    public const string Threads = "--threads";
    /// <summary>Короткий алиас --threads.</summary>
    public const string ThreadsShort = "-t";
    /// <summary>Число потоков на batch/prompt processing.</summary>
    public const string ThreadsBatch = "--threads-batch";
    /// <summary>Короткий алиас --threads-batch.</summary>
    public const string ThreadsBatchShort = "-tb";
    /// <summary>Маска CPU для batch/prompt processing.</summary>
    public const string CpuMaskBatch = "--cpu-mask-batch";
    /// <summary>Строго использовать только CPUs из маски для batch/prompt processing.</summary>
    public const string CpuStrictBatch = "--cpu-strict-batch";

    // ── Кэш подсказок и производительность ─────────────────────────────
    /// <summary>Prompt caching (default: enabled).</summary>
    public const string CachePrompt = "--cache-prompt";
    /// <summary>Отрицание --cache-prompt.</summary>
    public const string NoCachePrompt = "--no-cache-prompt";
    /// <summary>Мин. размер чанка для переиспользования кэша через KV shifting.</summary>
    public const string CacheReuse = "--cache-reuse";
    /// <summary>Внутренние замеры производительности libllama.</summary>
    public const string Perf = "--perf";
    /// <summary>Отрицание --perf.</summary>
    public const string NoPerf = "--no-perf";

    // ── Sampling ───────────────────────────────────────────────────────
    /// <summary>Температура (синоним --temperature; проект эмитит --temp).</summary>
    public const string Temp = "--temp";
    /// <summary>top-k sampling.</summary>
    public const string TopK = "--top-k";
    /// <summary>top-p sampling.</summary>
    public const string TopP = "--top-p";
    /// <summary>min-p sampling.</summary>
    public const string MinP = "--min-p";
    /// <summary>Штраф повторов последовательностей.</summary>
    public const string RepeatPenalty = "--repeat-penalty";
    /// <summary>Последние N токенов для штрафа повторов.</summary>
    public const string RepeatLastN = "--repeat-last-n";
    /// <summary>Presence penalty.</summary>
    public const string PresencePenalty = "--presence-penalty";
    /// <summary>Frequency penalty.</summary>
    public const string FrequencyPenalty = "--frequency-penalty";
    /// <summary>Зерно RNG (проект эмитит длинное имя --seed).</summary>
    public const string Seed = "--seed";

    // ── Speculative decoding (MTP) ─────────────────────────────────────
    /// <summary>Тип спекулятивного декодирования.</summary>
    public const string SpecType = "--spec-type";
    /// <summary>Значение --spec-type для MTP-головы (есть blk.&lt;last&gt;.nextn.eh_proj.weight).
    /// F3/m-4: выделен в константу, чтобы билдер не эмитил литерал «draft-mtp».</summary>
    public const string SpecTypeDraftMtp = "draft-mtp";
    /// <summary>Значение --spec-type для отдельного черновика (standalone draft, --spec-draft-model).</summary>
    public const string SpecTypeDraftSimple = "draft-simple";
    /// <summary>Файл черновика для спекулятивного декодирования (--model-draft / -md).</summary>
    public const string SpecDraftModel = "--spec-draft-model";
    /// <summary>Число черновых токенов (default: 3).</summary>
    public const string SpecDraftNMax = "--spec-draft-n-max";
    /// <summary>Минимум черновых токенов.</summary>
    public const string SpecDraftNMin = "--spec-draft-n-min";
    /// <summary>Минимальная вероятность черновика (greedy).</summary>
    public const string SpecDraftPMin = "--spec-draft-p-min";
    /// <summary>Тип KV черновика для K.</summary>
    public const string SpecDraftTypeK = "--spec-draft-type-k";
    /// <summary>Тип KV черновика для V.</summary>
    public const string SpecDraftTypeV = "--spec-draft-type-v";

    // ── Jinja и reasoning ──────────────────────────────────────────────
    /// <summary>Jinja-движок шаблонов для chat (default: enabled).</summary>
    public const string Jinja = "--jinja";
    /// <summary>Отрицание --jinja.</summary>
    public const string NoJinja = "--no-jinja";
    /// <summary>Reasoning в чате (default: auto — по шаблону).</summary>
    public const string Reasoning = "--reasoning";
    /// <summary>Короткий алиас --reasoning.</summary>
    public const string ReasoningShort = "-rea";
    /// <summary>Уровень reasoning-усилия для шаблона.</summary>
    public const string ReasoningEffort = "--reasoning-effort";
    /// <summary>Бюджет токенов на thinking (default: -1 = unrestricted).</summary>
    public const string ReasoningBudget = "--reasoning-budget";
    /// <summary>Сообщение при исчерпании бюджета thinking.</summary>
    public const string ReasoningBudgetMessage = "--reasoning-budget-message";
    /// <summary>Сохранять reasoning trace в истории (default: enabled).</summary>
    public const string ReasoningPreserve = "--reasoning-preserve";
    /// <summary>Отрицание --reasoning-preserve.</summary>
    public const string NoReasoningPreserve = "--no-reasoning-preserve";
    /// <summary>Формат извлечения reasoning-тегов (в проекте не используется).</summary>
    public const string ReasoningFormat = "--reasoning-format";
  }
}
