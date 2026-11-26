using LlmScanHelper.Models;

namespace LlmScanHelper.Texts
{
  /// <summary>
  /// Popup-подсказки (ToolTip) для элементов управления:
  /// зачем параметр, на что влияет, дефолт и ссылка на документацию.
  /// </summary>
  public static class ToolTips
  {
    private const string ServerDoc = "Дока: " + AppDefaults.ServerReadmeUrl;
    public const string ModelCombo =
      "Выбор модели. При смене модели подтягивается её сохранённый профиль из settings.json\n" +
      "(контекст, KV, MTP, reasoning, mmproj, алиас).";

    public const string DraftMarker =
      "[draft] в имени — это отдельный файл для --model-draft (спекулятивный предиктор, mtp-/draft/-mtp-…)." +
      " Не заменяет основную модель и не грузится через -m. Включается только как черновик к основной модели";

    public const string ScanButton =
      "Перечитать дерево моделей. Параметры не сбрасываются — они восстанавливаются из хранилища.";

    public const string SettingsButton =
      "Настройки: корневые каталоги моделей (добавить/удалить/изменить). Открывается в\n"
      + "отдельном окне поверх главного.";

    public const string HelpButton =
      "Справка: памятка «почему так» — объяснение решений по параметрам сборки.";

    public const string ScanGGUF =
      "Сканировать GGUF";

    public const string RefreshGpu =
      "Опросить llama-server --list-devices: свободная VRAM, авто-подстановка CUDA0/CUDA1...\n" +
      "Нужна для fit-target и оценки распределения слоёв. llama-server должен быть в PATH.";

    public const string Alias =
      "--alias: имя модели, которое видит API-клиент (model=\"...\").\n" +
      "Влияние: только на идентификацию в API, на скорость/память не влияет.\n" +
      "Регистр сохраняется как в имени файла (GPT, UD и аббревиатуры не трогаются).\n" +
      "Изменённый вручную алиас запоминается для модели и не перегенерируется.";

    public const string CopyAlias =
      "Копировать алиас в буфер обмена.";

    public const string ToolsDetect =
      "Эвристика «умеет ли модель tool-calls» (агентная работа) по GGUF:\n" +
      "1) скан всех ключей tokenizer.chat_template* — есть ли в jinja-шаблоне\n" +
      "   обработка tools / tool_calls / role==tool;\n" +
      "2) словарь спец-токенов — есть ли токены вида <tool_call>, [TOOL_CALLS].\n" +
      "«да» — шаблон умеет инструменты: для агентов держи --jinja включённым.\n" +
      "«нет» — шаблон есть, но tools там нет: функции через этот шаблон не заведутся.\n" +
      "«неизвестно» — шаблона в GGUF нет: llama-server подберёт встроенный по семейству.\n" +
      "Это прокси-оценка: финальное поведение зависит ещё от сборки llama.cpp\n" +
      "и от того, обучалась ли модель вызывать функции.";

    public const string ReasoningDetect =
      "Почему вердикт по reasoning (trace-рассуждениям): скан tokenizer.chat_template* — есть ли\n" +
      "   в jinja-шаблоне маркеры trace (enable_thinking / reasoning_content / loop для трека).\n" +
      "«да» — маркер найден в исполняемой части шаблона.\n" +
      "«нет» — шаблон есть, но маркера нет.\n" +
      "«неизвестно» — шаблона в GGUF нет: сервер подберёт по семейству.\n" +
      "Это прокси-оценка по статическому анализу шаблона, а не запуск модели.";

    public const string PreserveDetect =
      "Почему вердикт по «сохраняет лимодель reasoning во всей истории»: анализ структуры jinja-шаблона —\n" +
      "   циклы/переменные, охватывающие все assistant-сообщения, а не только последнее.\n" +
      "«да» — структура сохраняет trace в полном контексте.\n" +
      "«нет» — шаблон есть, но сохраняет только последнее сообщение.\n" +
      "«неизвестно» — шаблона в GGUF нет.\n" +
      "Это прокси-оценка по статическому анализу шаблона.";

    public const string EffortDetect =
      "Почему вердикт по «читает лимодель reasoning_effort / reasoning_strength»: анализ jinja-шаблона на\n" +
      "   переменную усилия и её использование в trace.\n" +
      "«да» — переменная усилия найдена. Список значений читается из help llama-server --reasoning-effort.\n" +
      "«не определённый» — поддержка есть, но точный список определить нельзя: задавайте серверное значение.\n" +
      "«нет» — шаблон есть, но переменную усилия не читает.\n" +
      "«неизвестно» — шаблона в GGUF нет.\n" +
      "Это прокси-оценка по статическому анализу шаблона.";

    public const string JinjaFlag =
      "--jinja: использовать chat-шаблон из GGUF вместо встроенных эвристик сервера.\n" +
      "Зачем: именно с --jinja llama-server передаёт модели tools из OpenAI-запроса\n" +
      "и парсит её ответ в tool_calls (агентная работа, функции, MCP-клиенты).\n" +
      "Без шаблона в GGUF сервер подберёт приближение по семейству модели.\n" +
      "Включается автоматически, если сканер нашёл в шаблоне обработку tools;\n" +
      "ручное переключение запоминается в профиле модели.";

    public const string Context =
      "Контекст окна, токенов (-c).\n" +
      "Влияет: объём KV-кэша, RS-cache и scratch — чем больше, тем больше VRAM.\n" +
      "Дефолт UI: 32768. Для агента сначала 32k; 64k только когда реально нужно.";


    public const string ContextMode =
      "Режим задания общего контекста (-c) и размера KV-пула.\n" +
      "Политика эмиссии: «Общий пул» передаёт -c и НЕ передаёт лимит на слот; «Лимит на слот» передаёт --kv-unified-per-slot и НЕ передаёт -c; «По умолчанию модели» не передает ни того, ни другого.\n" +
      "«Общий пул» (-c): суммарный контекст для всех слотов разом. Сохранённый лимит на слот в этом режиме НЕ эмитируется — он только режет каждый слот (n_ctx_slot = min из пула, лимита на слот и контекст обучения модели).\n" +
      "«Лимит на слот» (--kv-unified-per-slot): лимит на один слот; приложение не передаёт -c, а сервер рассчитывает общий пул как (число слотов -np) * (лимит на слот). «Общий KV/context budget» и «число слотов -np» — разные понятия; единый лимит на слот НЕ позволяет задать разные лимиты разным слотам.\n" +
      "«По умолчанию модели»: -c не передаётся (ctx-size=0 = взять из модели); лимит на слот тоже не передаётся.";
    public const string PerSlotContextLimit =
      "--kv-unified-per-slot: контекстный лимит на один параллельный слот (в токенах).\n" +
      "Задается в режиме «Лимит на слот». Когда -c не задан, сервер размерит общий KV-пул как (число слотов -np) * (лимит на слот). Дефолт: не задано — поведение без изменений.\n" +
      "Это единый лимит для всех слотов — он НЕ позволяет задать разные лимиты разным слотам.";
    public const string UnifiedKv =
      "--kv-unified: единый общий KV-буфер на все последовательности (слоты).\n" +
      "Включено по умолчанию, если число слотов (-np) равно auto (-1 → сервер ставит 4 слота и включает unified KV).\n" +
      "При включённом unified KV каждый слот может использовать весь пул; при выключенном пул делится между слотами (и округляется до кратного 256*число_слотов). Дефолт: enabled.";

    public const string RopeScaling =
      "--rope-scaling none|linear|yarn: тип масштабирования RoPE (как обрабатывается частота позиций).\n"
      + "«по умолчанию» — из GGUF модели; если там нет — linear. none — отключает масштабирование (freq_scale=1).\n"
      + "yarn — включает YaRN — интерполяцию/экстраполяцию для расширения контекста. common/arg.cpp:2285-2293.";
    public const string RopeScale =
      "--rope-scale N (N > 1): масштаб RoPE — rope_freq_scale = 1/N. Расширяет «видимый» контекст в N раз за счет частот.\n"
      + "ВАЖНО: флаг МЕНЯЕТ только частоты RoPE, а НЕ поднимает -c (размер буфера). Токенов реально не станет, пока -c не поднят\n"
      + "(ориентир: -c ≈ N × orig-ctx). При заданном масштабез явного типа подставляется --rope-scaling yarn. common/arg.cpp:2294-2300.";
    public const string YarnOrigCtx =
      "--yarn-orig-ctx N: «истинный» обучающий контекст модели для YaRN (default: из модели, 0 = из модели).\n"
      + "Используется сервером для расчета масштаба коррекции YaRN. Задавайте равным реальною контексту, на котором модель обучалась.\n"
      + "common/arg.cpp:2316-2321.";
    public const string YarnAdvanced =
      "Свёрнутая группа продвинутых параметров YaRN (по умолчанию -1 = не эмитировать, берет дефолты сервера).";
    public const string YarnExtFactor =
      "--yarn-ext-factor N: доля экстраполяции в коррекции YaRN (default: из модели, -1 = не эмитировать). common/arg.cpp:2323-2328.";
    public const string YarnAttnFactor =
      "--yarn-attn-factor N: масштаб фактора внимания в YaRN (mscale; default: из модели, -1 = не эмитировать). common/arg.cpp:2330-2335.";
    public const string YarnBetaSlow =
      "--yarn-beta-slow N: «медленная» граница размерностей в YaRN (default: из модели, -1 = не эмитировать). common/arg.cpp:2337-2342.";
    public const string YarnBetaFast =
      "--yarn-beta-fast N: «быстрая» граница размерностей в YaRN (default: из модели, -1 = не эмитировать). common/arg.cpp:2344-2348.";

    public const string KvK =
      "--cache-type-k: тип квантования K-кэша.\n" +
      "q8_0 — рабочий компромисс; q4_0 экономит память, но на длинном контексте\n" +
      "может сильнее влиять на качество. С FlashAttention нужна сборка с FA-квант-кernels.";

    public const string KvV =
      "--cache-type-v: тип квантования V-кэша. См. подсказку KV K.";


    public const string KvOffload =
      "--kv-offload: выгрузка KV-кэш'а на CPU (RAM), когда не хватает VRAM.\n" +
      "Отдельно от выгрузки весов на GPU — держит в оперативе именно KV-кэш, а не веса модели. Дефолт: enabled.";
    public const string OpOffload =
      "--op-offload / --no-op-offload: выгрузка хост-операций (эмбеддинги, output_norm) на GPU.\n" +
      "По умолчанию хостовые операции выполняются GPU-бэкендом; «по умолчанию» — не менять (сервер сам включает).\n" +
      "Выключение переводит их обратно на CPU. Отдельно от выгрузки KV-кэша. common/arg.cpp:2908-2914.";
    public const string CacheRam =
      "--cache-ram N: максимальный размер кэш-буфера в MiB в RAM (backed cache), НЕ активный GPU KV-кэш.\n" +
      "Отдельный RAM-буфер для кэширования — не путать с активным KV-кэшем на GPU и с prompt cache. Дефолт 8192 MiB; -1 = без лимита; 0 = отключить.";
    public const string CacheIdleSlots =
      "--cache-idle-slots / --no-cache-idle-slots: сохранять свободные (idle) слоты в prompt cache при новой задаче и очищать их при использовании unified KV.\n" +
      "Кэш idle-слотов — это RAM-backed буфер (требует --cache-ram); отличается и от активного GPU KV-кэша, и от обычного prompt cache. Дефолт: enabled.";

    public const string MoeCacheMiB =
      "--moe-cache-mib N: размер кэша в MiB для MoE-экспертов, удерживаемых на CPU (gpu_cache_size в CPU).\n" +
      "Оптимальный компромисс для MoE-моделей: часть весов экспертов на CPU, но с кэшом для скорости. 0 (или поле не заполнено) — без кэша; отрицательное значение — ошибка. Требует включения MoE в CPU («Эксперты в CPU»). common/arg.cpp:2728-2736.";
    public const string CpuMoe =
      "Эксперты в CPU: как распределить MoE-эксперты между GPU и CPU.\n" +
      "«Авто» — всё по умолчанию (эксперты на GPU, кэш не задаётся); «Все» — все MoE-эксперты на CPU (--cpu-moe); «Первые N» — только первые N слоёв MoE на CPU (--n-cpu-moe N).\n" +
      "Включение MoE в CPU отключает pipeline parallelism (llama-context.cpp) и отключает --fit: приложение предупредит, но не упадёт. common/arg.cpp:2711-2719.";
    public const string NCpuMoe =
      "«Первые N» (выбор в комбо «Эксперты в CPU»): только первые N слоёв MoE-экспертов удерживаются на CPU (--n-cpu-moe N), остальные — на GPU. N — неотрицательное число слоёв; в сочетании с --moe-cache-mib кэшится именно CPU-часть экспертов. common/arg.cpp:2718-2719.";
    public const string CtxCheckpoints =
      "--ctx-checkpoints / --swa-checkpoints N: максимум контекстных чекпоинтов на один слот.\n" +
      "Дефолт сервера: 32.";
    public const string CheckpointMinStep =
      "--checkpoint-min-step N: минимальное расстояние между контекстными чекпоинтами в токенах.\n" +
      "Дефолт сервера: 8192; 0 = без минимума.";

    public const string Flash =
      "-fa auto|on|off — FlashAttention.\n" +
      "auto — решает runtime; on — принудительно; с квантованным KV проверяй лог.\n" +
      "Кастомная сборка: GGML_CUDA_FA_ALL_QUANTS=ON.";

    public const string LoadMode =
      "--load-mode {auto,none,mmap,mlock,mmap+mlock,dio} — способ загрузки весов модели.\n" +
      "auto — mmap, если устройство поддерживает (дефолт сервера); none — без режима загрузки;\n" +
      "mlock — держать модель в RAM, не свапать; dio — Direct I/O, если доступен.\n" +
      "--lazy-mode бессмысленен при none/dio (нет mmap). «по умолчанию (auto)» = серверный дефолт.";

    public const string LazyMode =
      "--lazy-mode {on,auto,off} — ленивое чтение крупных тензоров (таблица эмбеддингов) построчно\n" +
      "по мере надобности, а не целиком в RAM. Требует mmap: бессмысленно при --load-mode none/dio.\n" +
      "auto — lazy только для тензоров > 4 GiB. Экономит RAM на моделях с большой матрицей\n" +
      "эмбеддингов (122B, Qwen3.8), если RAM в дефиците; не влияет на VRAM. «по умолчанию (auto)» = серверный дефолт.";

    public const string Mode =
      "AUTO — llama.cpp сам раскладывает модель (--fit on), точный -ngl не задаётся.\n" +
      "MANUAL — экспертный: --fit off, явный -ngl и --tensor-split (пропорции!).\n" +
      "Для новой модели начинай с AUTO + профиль «Только вычислительная».";

    public const string Devices =
      "--device: список устройств в порядке передачи --fit-target.\n" +
      "Кнопка «Обновить GPU» подставляет реальные CUDA-id автоматически.";

    public const string SplitMode =
      "--split-mode layer|row|tensor|none (MANUAL-режим).\n" +
      "layer — правильный дефолт для вычислительной и desktop-карт на разных PCIe; tensor — экспериментальный.";

    public const string ReserveCompute =
      "Целевой запас свободной VRAM на вычислительной карте ПОСЛЕ загрузки (--fit-target), GiB.\n" +
      "Вычислительная карта без Windows/WDDM: достаточно 0.50 GiB технического запаса.";

    public const string ReserveDesktop =
      "Целевой запас свободной VRAM на карте с рабочим столом ПОСЛЕ загрузки (--fit-target), GiB.\n" +
      "С рабочим столом связан WDDM: SAFE=3.00, BALANCED=2.50, AGGRESSIVE=2.00.\n" +
      "Ниже 2.00 GiB UI намеренно не даёт поставить. Это НЕ hard-cap — не открывай\n" +
      "новые GPU-приложения во время работы модели.";

    public const string ManualNgl =
      "-ngl: сколько блоков (слоёв) выгружать на GPU, MANUAL-режим.\n" +
      "В AUTO не трогается — раскладку делает --fit. OOM здесь — ответственность ручной раскладки.";

    public const string TensorSplit =
      "--tensor-split X,Y: ПРОПОРЦИИ распределения offload между устройствами, НЕ слои.";

    public const string Batch =
      "-b: логический batch (в основном prompt processing).\n" +
      "Дефолт 2048. Больше batch — крупнее шаг prefill, больше scratch.";

    public const string UBatch =
      "-ub: физический кусок batch (uvirtual batch), влияет на scratch и скорость prefill.\n" +
      "Дефолт 512. Для вычислительной карты полезно БЕНЧМАРКОМ проверить 64/128/256/512/1024.\n" +
      "Не должен быть больше -b.";

    public const string Slots =
      "-np: число параллельных слотов (одновременных запросов).\n" +
      "Для одного coding-agent быстрее/предсказуемее 1: параллельность делит\n" +
      "ресурсы и контекст между слотами.";

    public const string Threads =
      "-t: CPU-потоки генерации (0 = авто). Речь про CPU-часть вычислений (offload/общие слои).";

    public const string ThreadsBatch =
      "-tb: CPU-потоки prompt processing (0 = авто).";


    public const string CpuMaskBatch =
      "--cpu-mask-batch 0xFFFF: маска CPU для batch/prompt processing (0 = авто, все ядра).";

    public const string CpuStrictBatch =
      "--cpu-strict-batch 1: строго использовать только CPUs из маски --cpu-mask-batch для batch.";

    public const string PromptCache =
      "--cache-prompt / --no-cache-prompt: кэширование промпта между запросами.\n" +
      "Сервер по умолчанию кэширует. Для чистого benchmark можно отключить.";

    public const string CacheReuse =
      "--cache-reuse N: переиспользование кусков кэша (минимальный размер блока).\n" +
      "Помогает агентам на повторяющихся длинных префиксах; для ЧИСТОГО benchmark держи 0.";

    public const string SsePing =
      "--sse-ping-interval N (сек): пинг SSE-потока, чтобы соединение не висело немым\n" +
      "во время долгого prefill. Рекомендуется 10–15 с.";

    public const string Timeout =
      "--timeout N (сек): HTTP-таймаут сервера.\n" +
      "Если агент имеет свой жёсткий timeout, его тоже надо увеличить в настройках агента.";

    public const string Perf =
      "--perf: вывод времени prompt/eval в ответе (полезно для замеров).";

    public const string Host =
      "--host: адрес, который слушает llama-server. 127.0.0.1 — только локально.";

    public const string Port =
      "--port: порт llama-server (не занимай его другими сервисами).";

    public const string Mtp =
      "--spec-type draft-mtp: мульти-токен предикшн (спекулятивный декодинг через MTP-блок модели).\n" +
      "Ускоряет decode при хорошем acceptance, но расходует память и требует свободной VRAM.\n" +
      "Дефолты llama.cpp: draft max=3, draft min=0; min не больше max.\n" +
      "На пограничной по VRAM модели сначала добейся стабильной работы БЕЗ MTP.";

    public const string ExternalMtpHead =
      "Внешняя MTP-голова (standalone draft): отдельный файл-черновик, подключается через\n" +
      "--spec-type draft-simple --spec-draft-model <файл>. Нужен для моделей без встроенной\n" +
      "MTP-блока (например Qwen3.8-Flash-Next): черновик — самостоятельный GGUF рядом с моделью.\n" +
      "Приоритет у выбранной внешней головы; если голова не выбрана — используется встроенная MTP\n" +
      "(--spec-type draft-mtp). Путь берётся из файла рядом с моделью в той же папке.";

    public const string DraftMax =
      "--spec-draft-n-max: максимум черновых токенов за шаг MTP (дефолт 3).";

    public const string DraftMin =
      "--spec-draft-n-min: минимум черновых токенов (дефолт 0). Никогда не больше draft max.";

    public const string DraftP =
      "--spec-draft-p-min: порог вероятности принятия чернового токена. 0 = не передавать флаг.";

    public const string DraftKv =
      "Тип квантования KV-кэша спекулятивного (draft) контекста MTP.";

    public const string Reasoning =
      "--reasoning on|off|auto: режим рассуждений (для thinking-моделей).\n" +
      "auto — runtime решает сам по чат-шаблону (дефолт); on — всегда включено; off — всегда выкл.\n" +
      "Бюджет и сообщение доступны при on и auto (при off не передаются).\n" +
      "Детектится по чат-шаблону (enable_thinking/reasoning) и тегам GGUF.";

    public const string ReasonBudgetMessage =
      "--reasoning-budget-message: сообщение про исчерпание бюджета рассуждений.\n" +
      "Передаётся при непустом значении. Выбор из общего списка (все модели)\n" +
      "или ввод нового текста (добавится в общий список). Дефолт — стандартный текст;\n" +
      "при очищенном поле флаг не передаётся (дефолт runtime — none).";

    public const string ReasonBudgetMessageEditor =
      "Открыть окно редактора сообщений: добавить, удалить или изменить\n" +
      "сообщения из общего списка (все модели). При удалении сообщение удаляется\n" +
      "у всех моделей сразу.";

    public const string ReasonBudget =
      "Бюджет reasoning-токенов (флаг задаётся константой ReasoningBudgetFlag).\n" +
      "0 — флаг не передаётся (runtime — без лимита), но при режиме on берётся минимальный\n" +
      "бюджет 1024 (DefaultReasonBudgetMinimum).\n" +
      "Рекомендация: 4–8k в рутине, 16–32k в сложном коде.";


    public const string ReasoningEffort =
      "--reasoning-effort LEVEL: уровень рассуждений для thinking-моделей.\n" +
      "Пишите уровень усилий: сколько «размышлений» тратит модель на ответ. «default» — оставить дефолт шаблона модели; либо уровень: minimal, low, medium, high, xhigh, max. Дефолт: default.\n" +
      "Модель почти всегда поддерживает лишь подмножество значений — точный список определяется по чат-шаблону модели (вердикт Effort). Поле скрыто, если модель не рассуждает.";
    public const string ReasoningPreserve =
      "--reasoning-preserve / --no-reasoning-preserve: сохранять trace рассуждений во всей истории, а не только в последнем assistant-сообщении.\n" +
      "Дефолт: enabled. Совместим с шаблонами, имеющими способность 'supports_preserve_reasoning'.";

    public const string MmprojEnabled =
      "--mmproj: подключить мультимодальный проектор (картинки/видео -> модель).\n" +
      "Файлы mmproj*.gguf ищутся только в папке модели.\n" +
      "Влияние: проектор загружается дополнительно (см. его размер рядом).\n" +
      "Дока: " + AppDefaults.MtmdReadmeUrl;

    public const string MmprojCombo =
      "Выбор mmproj-файла. Ищутся только в папке модели.\n" +
      "Дока: " + AppDefaults.MtmdReadmeUrl;

    public const string SamplingEnabled =
      "Общий выключатель: передавать ли sampling-параметры в команду llama-server.\n" +
      "Это ДЕФОЛТЫ СЕРВЕРА — их можно переопределять в каждом API-запросе.\n" +
      "Для чистого benchmark держи выключенным (runtime использует свои дефолты).";

    public const string Temp =
      "--temp: температура сэмплинга. Выше — креативнее/случайнее, ниже — детерминированнее.\n" +
      "0 = жадный выбор. Для кода часто 0.0–0.6; дефолт llama-server 0.8.";

    public const string TopK =
      "--top-k: ограничение кандидатов K самыми вероятными токенами. 0 = отключено.";

    public const string TopP =
      "--top-p: nucleus sampling — отсечение хвоста распределения по накопленной вероятности.";

    public const string MinP =
      "--min-p: отсечение токенов ниже p * max_probability. Мягкая альтернатива top-p.";

    public const string RepeatPenalty =
      "--repeat-penalty: штраф за повторение уже сгенерированных токенов.\n" +
      "1.0 = выключен. Осторожно: слишком высокий ломает код и URL.";

    public const string RepeatLastN =
      "--repeat-last-n: сколько последних токенов учитывать штрафом повтора.";

    public const string PresencePenalty =
      "--presence-penalty: аддитивный штраф за факт появления токена. 0 = выключен.";

    public const string FrequencyPenalty =
      "--frequency-penalty: штраф, растущий с частотой токена. 0 = выключен.";

    public const string Seed =
      "--seed: зерно генератора. -1 = случайное. Фиксированный seed делает прогон воспроизводимым.";

    public const string BuildButton =
      "Собрать строку запуска llama-server из текущих параметров (и обновить предупреждения\n" +
      "и оценку распределения слоёв).";

    public const string CopyButton =
      "Скопировать строку запуска в буфер обмена (формат cmd; кавычки уже расставлены).";

    public const string LayerEstimate =
      "ГРУБАЯ оценка: блоки (веса + KV по выбранному типу) раскладываются по картам\n" +
      "по остатку свободной VRAM после fit-target. Не учитывает RS-cache, scratch,\n" +
      "speculative context. Точную раскладку делает llama.cpp через --fit.";

    public const string FitTargets =
      "Как будет выглядеть --fit-target в команде: свободная VRAM минус резервы,\n" +
      "в порядке --device. MiB считаются из GiB (1024^3).";

    public const string MtpInfoRow =
      "MTP (multi-token prediction): есть ли в модели встроенные слои доп. предсказания.\n" +
      "Тип: nextn / mtp / доп. блоки — как реализовано; +N токенов за шаг — сколько доп.\n" +
      "токенов модель умеет предсказать (по числу MTP-слоёв).";

    public const string MultimodalRow =
      "Мультимодальность: найден ли рядом с моделью файл-проектор mmproj*.gguf.\n" +
      "Включается в блоке «Мультимодальность (--mmproj)».";

    public const string ReasoningRow =
      "Рассуждения: есть ли поддержка режима рассуждений (в chat-шаблоне найдено\n" +
      "enable_thinking/reasoning или тег reasoning). Включается чекбоксом «reasoning ВКЛ».";

    public const string QuantizationRow =
      "Квантование МОДЕЛИ (не KV-кэша). Значение — из GGUF: general.file_type, если ключ есть;\n" +
      "иначе — оценка по фактическим весам body-тензоров (≥2D слои, без эмбеддингов и выходного\n" +
      "тензора) через таблицу llama_ftype. Метаданные догадкой не перебиваются.\n" +
      "Снизу: bpw (бит на вес, в среднем по всем тензорам), распределение ggml-типов с долями\n" +
      "и заметки о расхождениях (метаданные vs фактические веса, токен в имени файла).";

    public const string ShardInfoRow =
      "Файлы шарда: одиночная модель — «1 файл»; набор multi-file (<stem>-0000N-of-0000M.gguf) —\n" +
      "«N файлов (shards)». Если шардов не хватает — ниже появится ⚠ со списком отсутствующих\n" +
      "файлов: llama-server не загрузит split-модель при нехватке любого шарда (грузка идёт только через первый шард 00001).";

    public const string CatalogCombo =
      "Список корневых каталогов с моделями. Каталог добавляется, удаляется или редактируется кнопками ниже.";

    public const string AddCatalog =
      "Добавить новый корневой каталог с моделями (выбор папки).";

    public const string RemoveCatalog =
      "Удалить выбранный каталог. Последний каталог удалить нельзя.";

    public const string EditCatalog =
      "Изменить путь выбранного каталога (выбор папки).";
  }
}