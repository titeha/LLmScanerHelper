# LLM Scan Helper v5 (MVVM; WPF + Avalonia)

Сканер GGUF + генератор параметров `llama-server` для одной или нескольких видеокарт
(вычислительных и с рабочим столом):
безопасный AUTO `--fit`, MANUAL-режим, MTP, reasoning, мультимодальность (mmproj),
sampling-параметры разработчика, сохранение профилей и оценка бюджета памяти на GPU.

Прямой потомок LINQPad-скрипта v3: формулы и флаги перенесены 1:1,
памятка «ПОЧЕМУ ТАК» доступна в приложении в отдельном окне **«Справка (?)»** (кнопка в заголовке).

## Сборка и запуск

Требуется [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
(или готовый runtime: .NET 10 Desktop Runtime на Windows, .NET 10 Runtime на Linux).
Артефакты сборки — в корневом `artifacts/`, см. `Directory.Build.props`.

### На Windows

Сборка всего решения (обе оболочки — WPF и Avalonia):

```cmd
dotnet build -c Release
```

Запуск WPF-версии:

```cmd
dotnet run -c Release --project UI/LlmScanHelper.UI.Windows
```

Готовый exe: `artifacts\bin\LlmScanHelper.UI.Windows\release\LLMScanHelper.exe`.

### На Linux (Avalonia)

Сборка и запуск на самой Linux-машине:

```bash
dotnet build -c Release UI/LlmScanHelper.UI.Linux
dotnet run -c Release --project UI/LlmScanHelper.UI.Linux
```

Кросс-сборка с Windows под linux-x64:

```cmd
dotnet build -c Release UI/LlmScanHelper.UI.Linux -r linux-x64 --self-contained false
```

Результат: `artifacts\bin\LlmScanHelper.UI.Linux\release_linux-x64\` (исполняемый
`LLMScanHelper` + dll; запускать на Linux с .NET 10 runtime).

Примечание: целиком решение на Linux не собирается — WPF-проект требует Windows
(NETSDK1100); собирайте `UI.Linux`, он сам тянет Core и UI.Common.

## Открытие в IDE

- **Visual Studio 2022** (17.12+, рабочая нагрузка «Разработка классических приложений .NET»):
  откройте `LLMScanHelper.sln` (или папку через «Открыть папку») → `F5` — сборка,
  отладка и XAML-редактор работают из коробки.
- **VS Code**: установите .NET 10 SDK и расширение **C# Dev Kit**
  (VS Code сам предложит его через `.vscode/extensions.json`).
  Открыть папку проекта → `Ctrl+Shift+B` (сборка), `F5` (запуск с отладкой).
  Визуального XAML-дизайнера нет — только подсветка и подсказки.

## Что где

Решение `LLMScanHelper.sln` — 5 проектов (после расщепления Core/UI):
**Core** (`Core/LlmScanHelper.Core/`, net10.0) — доменная логика, без UI;
**UI.Common** (`UI/LlmScanHelper.UI.Common/`, net10.0) — MainViewModel и абстракции, без WPF;
**UI.Windows** (`UI/LlmScanHelper.UI.Windows/`, net10.0-windows) — WPF-оболочка (Windows);
**UI.Linux** (`UI/LlmScanHelper.UI.Linux/`, net10.0) — Avalonia-оболочка (Linux);
**Tests** (`tests/LLMScanHelper.Tests/`, net10.0) — xUnit (584 теста).

| Файл | Назначение |
|---|---|
| `Core/LlmScanHelper.Core/GgufInfo.cs` | парсер GGUF (архитектура, блоки, KV, MTP/nextn, reasoning, tools) |
| `Core/LlmScanHelper.Core/GgufScannerService.cs` | обход дерева моделей, **группировка split-наборов** (`stem-0000N-of-0000M.gguf`) в одну запись, издатель, поиск mmproj, draft-файлы |
| `Core/LlmScanHelper.Core/GgufModelReader.cs` | агрегация multi-file: метаданные из шарда `split.no==0`, тензоры со всех шардов, размер = Σ fileLen, сверки split.count/tensors.count, статус `SplitStatus` (в т. ч. `Incomplete`) |
| `Core/LlmScanHelper.Core/GpuService.cs` | `llama-server --list-devices` (парсинг CUDA-id и свободной VRAM) |
| `Core/LlmScanHelper.Core/LayerEstimator.cs` | грубая оценка раскладки блоков (веса+KV) по картам |
| `Core/LlmScanHelper.Core/Command/LlamaServerCommandBuilder.cs` | строка запуска llama-server + список предупреждений (`Build`/`BuildWarnings`) — единственный источник флагов |
| `Core/LlmScanHelper.Core/Command/LlamaServerParams.cs` | объект-параметры для сборщика: все поля команды в одном месте |
| `Core/LlmScanHelper.Core/Gpu/FitTargets.cs` | математика `--fit-target`: разбор устройств, резервы GiB→MiB |
| `Core/LlmScanHelper.Core/Estimation/LayerEstimateFormatter.cs` | текстовое форматирование оценки бюджета памяти на GPU |
| `Core/LlmScanHelper.Core/AliasBuilder.cs` | генератор алиаса из имени файла (убирает квант-теги) |
| `Core/LlmScanHelper.Core/AppDefaults.cs` | константы по умолчанию (корень моделей, контекст, порт, хост) |
| `Core/LlmScanHelper.Core/ModelTypes.cs` | доменные типы: ModelEntry, MmprojEntry, GpuDeviceInfo, GpuQueryResult |
| `Core/LlmScanHelper.Core/GgmlTypes.cs` | таблица ggml-типов (ggml_type↔Id, bytes на тип, `Bytes`, `Bpw`) — источник истины для квантования (static_assert) |
| `Core/LlmScanHelper.Core/LlamaFtype.cs` | соответствие `general.file_type` ↔ метки `llama_ftype`, ggml_type → ftype |
| `Core/LlmScanHelper.Core/QuantizationInfo.cs` | определение квантования модели: метка из `general.file_type` (приоритет), оценка по body-доминанте, bpw, распределение типов, заметки о расхождении |
| `Core/LlmScanHelper.Core/Settings/SettingsStore.cs` | JSON-хранилище (portable) |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.cs` | ядро: состояние, параметры, команды, сканирование; DI: IClipboard/IUiWindows/IFolderPicker |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Model.cs` | инфо о модели, загрузка, мультимодальность (mmproj) |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.MtpReasoning.cs` | сервер (хост/порт), MTP, reasoning, jinja |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Gpu.cs` | GPU layout и опрос устройств |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Presets.cs` | пресеты |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Catalogs.cs` | корневые каталоги моделей |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Persistence.cs` | сохранение/загрузка настроек (дебаунс через Debouncer) |
| `UI/LlmScanHelper.UI.Common/ViewModels/MainViewModel.Output.cs` | сборка команды, предупреждения, оценка бюджета памяти, буфер обмена |
| `UI/LlmScanHelper.UI.Common/Services/IClipboard.cs`, `IUiWindows.cs`, `IFolderPicker.cs` | абстракции UI (`IFolderPicker` — async-only: `PickFolderAsync`); WPF-реализации — `UI.Windows/Platform/`, Avalonia-реализации — `UI.Linux/Platform/` |
| `UI/LlmScanHelper.UI.Common/Services/Debouncer.cs` | дебаунс (сохранение настроек, индикатор копирования) |
| `UI/LlmScanHelper.UI.Common/Texts/memo.md` | памятка «ПОЧЕМУ ТАК» (Markdown, показывается обычным текстом в окне «Справка») |
| `UI/LlmScanHelper.UI.Common/Texts/ToolTips.cs` | popup-подсказки по всем параметрам (зачем/влияет/дока) |
| `UI/LlmScanHelper.UI.Windows/App.xaml`, `App.xaml.cs` | старт приложения: темы MahApps, финальное сохранение при выходе |
| `UI/LlmScanHelper.UI.Windows/Windows/MainWindow.xaml` | каркас окна: панель (PanelTabView) + кнопки в заголовке (Настройки/Справка) |
| `UI/LlmScanHelper.UI.Windows/Views/PanelTabView.xaml` | основной UserControl на главном окне: параметры, инфо, команда |
| `UI/LlmScanHelper.UI.Windows/Views/SettingsTabView.xaml` | вкладка «Настройки» (каталоги моделей); встроена в SettingsWindow |
| `UI/LlmScanHelper.UI.Windows/Windows/SettingsWindow.xaml` | отдельное окно «Настройки», открывается из заголовка |
| `UI/LlmScanHelper.UI.Windows/Windows/HelpWindow.xaml` | отдельное окно «Справка» (памятка «Почему так»), открывается из заголовка |
| `UI/LlmScanHelper.UI.Windows/Views/MemoTabView.xaml` | UserControl с памяткой «ПОЧЕМУ ТАК» (используется в HelpWindow) |
| `UI/LlmScanHelper.UI.Windows/Controls/TextBoxHelpers.cs` | attached-поведение: коммит по Enter (TextBox / редактируемый ComboBox) |
| `UI/LlmScanHelper.UI.Windows/Controls/ToolTipLinker.cs` | кликабельные ссылки в тултипах (перехват «сквозного» клика) |
| `UI/LlmScanHelper.UI.Windows/Platform/WpfClipboard.cs`, `WpfUiWindows.cs`, `WpfFolderPicker.cs` | WPF-реализации абстракций из UI.Common |
| `UI/LlmScanHelper.UI.Linux/Program.cs`, `App.axaml(.cs)` | старт Avalonia: Fluent-тема, desktop-lifetime, финальное сохранение при выходе |
| `UI/LlmScanHelper.UI.Linux/MainWindow.axaml(.cs)` | главное окно: `DataContext = MainViewModel` (Avalonia-реализации), `InitializeAsync`/`FlushPendingSave` |
| `UI/LlmScanHelper.UI.Linux/Views/PanelTabView.axaml` | Avalonia-перенос основной панели (параметры, инфо, строка запуска) |
| `UI/LlmScanHelper.UI.Linux/Views/SettingsTabView.axaml`, `Windows/SettingsWindow.axaml` | окно «Настройки» (каталоги моделей) |
| `UI/LlmScanHelper.UI.Linux/Views/MemoTabView.axaml`, `Windows/HelpWindow.axaml` | окно «Справка» (памятка; читается из встроенного `Texts/memo.md` через `avares://`) |
| `UI/LlmScanHelper.UI.Linux/Platform/AvaloniaClipboard.cs`, `AvaloniaUiWindows.cs`, `AvaloniaFolderPicker.cs` | Avalonia-реализации абстракций из UI.Common |
| `UI/LlmScanHelper.UI.Windows/Assets/app.ico` / `app-icon.png` | иконка приложения (exe и окно) |

## Параметры

> Полный список флагов `llama-server` — в [официальной документации](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) (ссылка также есть в тултипах). Ниже — только то, что нужно для осмысленного выбора, с акцентом на то, как флаги взаимодействуют между собой.

### Режимы контекста, слоты и unified KV

Контекст задаётся в трёх режимах (приложение предлагает все три в комбобоксе «Режим контекста»):

- **Общий пул `-c`** — вы задаёте суммарный размер KV-пула в токенах (`--ctx-size`).
- **Лимит на слот `--kv-unified-per-slot`** — вы задаёте лимит на один слот; приложение не поставляет
  `-c`, а сервер сам считает общий пул как `n_parallel × per_slot` (см. ниже).
- **Из модели** — `-c` не задан (`0 = loaded from model`); размер берётся из обучения модели.

**Политика эмиссии флагов по режиму** (llama.cpp 0.9.0):

| Режим | `-c` (`--ctx-size`) | `--kv-unified-per-slot` |
|---|---|---|
| Общий пул | задаётся (`Context`) | **не эмитируется** (даже если лимит на слот сохранён в настройках) |
| Лимит на слот | **не эмитируется** | задаётся (`PerSlotContextLimit`) |
| Из модели | не эмитируется | не эмитируется |

Почему так: в режиме «Лимит на слот» явный `-c` отключает серверное авто-размерение пула
(`server.cpp` требует `n_ctx == 0`) и даёт oversize пула в `slots` раз, а в режиме «Общий пул»
унаследованный лимит на слот только режет каждый слот: фактический контекст слота
`n_ctx_slot() = min(n_ctx_seq, per_slot, n_ctx_train)`. Поэтому сохранённый «лимит на слот» во
внешних режимах не пересается в командную строку — значение в настройках остаётся и восстанавливается
при переключении режима.

Слоты (`-np/--parallel N`) и `--kv-unified` связаны напрямую:

- `-np` не задан → сервер сам ставит 4 слота **и** включает unified KV (default для auto).
- `--kv-unified` (единый буфер): каждый слот может использовать **весь** пул целиком.
- unified **выключен**: пул делится между слотами (и округляется до кратного `256 × n_seq_max`).

**Вычисляемый общий пул:** когда `-c` не задан и включён `--kv-unified-per-slot N`, сервер размерит
общий пул как `n_parallel × N`. Это делает сам `llama.cpp` — приложение только объясняет этот расчёт,
а точную раскладку по VRAM в AUTO всё равно выполняет runtime через `--fit`. При auto-слотах
(«-np» не задан) сервер берёт `n_parallel = 4`. Обратная сторона: сервер **не** поддерживает разные
лимиты на слотах — все слоты живут по одному `--kv-unified-per-slot`; если нужен раздельный лимит
на слот, используйте `-np 1`.

**Ограничение контекста слота:** даже при большом пуле каждый слот не превысит `n_ctx_train`
(контекст обучения из GGUF) и сам лимит на слот — см. `n_ctx_slot()` в `server-context.cpp`.

### Память: active KV, prompt cache и idle slot RAM

Это три разных механизма, их легко перепутать:

- **Active KV** — рабочий KV-кэш текущего контекста. Лежит в VRAM; при `--no-kv-offload` он переносится
  на CPU (медленнее). Переключатель `--kv-offload` / `--no-kv-offload` (по умолчанию включено).
- **Prompt cache** (`--cache-prompt`, `--cache-reuse`) — переиспользование общих префиксов промптов
  между запросами. Включено сервером по умолчанию; `--cache-reuse` помогает агентам на повторяющихся
  длинных преписках (для чистого benchmark часто держат `0`).
- **Idle slot RAM cache** (`--cache-ram`, `--cache-idle-slots`) — сохранение неактивных слотов в обычную
  RAM, а не в VRAM. `--cache-ram N` задаёт максимум кэша в MiB (**дефолт 8192**, `-1` — без лимита,
  `0` — выключить); `--cache-idle-slots` **требует** включённого `--cache-ram`.

Дополнительно:

- `--ctx-checkpoints` (`--swa-checkpoints`) — максимум чекпоинтов контекста на слот (дефолт 32).
- `--checkpoint-min-step` — минимальный шаг между чекпоинтами в токенах (дефолт 8192, `0` — без минимума).

### Типы KV-кэша

`--cache-type-k` и `--cache-type-v` задаются раздельно. Приложение предлагает девять значений, которые
сервер принимает: `f32`, `f16`, `bf16`, `q8_0`, `q4_0`, `q4_1`, `iq4_nl`, `q5_0`, `q5_1`.
**Дефолт сервера — `f16`.** Приложение исторически ставит `q8_0` по умолчанию — это компромисс между
памятью и качеством; на длинном контексте более точные `f16`/`bf16` берут больше VRAM, а
`q4_0`/`q4_1` могут сильнее влиять на качество. Если включён Flash Attention и KV квантован, нужная
сборка `llama.cpp` должна иметь соответствующие CUDA FA-кернелы.

### Роль карт и каталог GPU

Роль каждой видеокарты — **вычислительная** (без рабочего стола/WDDM) или **с рабочим столом**; если
роль не определена надёжно — карта считается «не определена» и для неё применяется консерративный
запас. Приложение не привязывает резерв к конкретному бренду/паре карт — резервы это ваши настройки,
а не «V100 + RTX».

Обнаруженные карты сохраняются в **каталог** в `settings.json` (раздел `Devices`, файл лежит рядом
с exe). На карту сохраняется: идентификатор, читаемое имя, объём в MiB по последнему опросу, роль,
резерв VRAM в GiB и дата последнего обнаружения.

- **При первом обнаружении** роль предлагается по имени карты (например `Tesla`/`V100`/`A100` →
  вычислительная, `GeForce`/`RTX`/`GTX` → с рабочим столом). Это догадка по имени, а не факт — вы
  исправляете её один раз, и с этого момента авторитетна сохранённая роль.
- **Порядок применения резерва**: 1) сохранённое в каталоге значение (сопоставление по Id, затем по
  имени); 2) дефолт по роли (вычислительная ≈ 0.50 GiB в SAFE, с рабочим столом ≈ 3.00 / 2.50 / 2.00
  GiB в SAFE/BALANCED/AGGRESSIVE); 3) консерративный запас при неизвестной роли (не ниже максимума из
  обоих низов). Ниже 2 GiB приложение резерв не предлагает намеренно.
- `--fit-target` — это **целевой запас** свободной VRAM, который runtime старается оставить после
  загрузки модели; он **не является аппаратным hard-cap** — если после загрузки открыть новое GPU-приложение,
  новый потребитель может съесть этот запас.

### Оценка бюджета памяти

Оценка памяти в приложении — это **бюджет и ограничения**, а не предсказание точной раскладки. В
AUTO-режиме раскладку по свободной VRAM на момент загрузки выполняет сам `llama.cpp` через `--fit`.
Приложение показывает, сколько памяти займут веса и KV-кэш «грубо», чтобы вы понимали, вписывается ли
модель в доступный объём после учёта fit-target. «Ровно N слоёв на GPU» приложение не обещает —
особенно для гибридных (`qwen35`, `deepseek2`/MLA, recurrent/SSM) архитектур: у них состояние слоя
зависит от архитектуры (например recurrent-состояние постоянно и не растёт с контекстом, а MLA имеет
сжатый латентный KV), поэтому формула «блоки × контекст» больше не работает как точная оценка.

- **Хранилище**: `settings.json` создаётся **рядом с exe** (portable-режим).
  Глобальные параметры (GPU/сервер/sampling) + по-модельные профили
  (контекст, KV, MTP, reasoning, mmproj, алиас) — восстанавливаются
  между сессиями и перечитываниями моделей. Битый файл уводится в `settings.json.bad`.
- **Корень моделей**: по умолчанию `W:\LLStudio\Models`, правится в интерфейсе.
- **Multi-file (split) модели**: набор `<stem>-0000N-of-0000M.gguf` в одной папке показывается
  **одной** записью каталога (по stem). В `-m` уходит путь первого шарда `-00001-of-0000M.gguf` —
  llama.cpp грузит split-модель только через первый шард («model must be loaded with the first split»).
  Метаданные (архитектура, блоки, контекст, tool-calls, `general.file_type`) читаются из шарда
  `split.no == 0` (то есть `00001`), тензоры собираются со всех шардов, а размер — сумма файлов.
  Если шарда не хватает, запись помечается неполной, называется отсутствующий файл и перед запуском
  выводится предупреждение — приложение не «тихо занижает» размер и не подставляет произвольный шард.
  Отдельные draft-файлы (`mtp-*`, `draft-*`, `*-draft*`, `*-mtp*`) показываются с суффиксом `[draft]` —
  это файл спекулятивного предиктора (`--model-draft`), его не путают с основной моделью.
- **«Квантование» в инфо о модели** — квантование **модели** из GGUF (`general.file_type` через таблицу
  `llama_ftype`), а не квантование KV-кэша. KV-квантование (`--cache-type-k` / `--cache-type-v`) —
  отдельный параметр со своим комбобоксом. Если ключа `general.file_type` нет, значение считается по
  доминирующему типу среди ≥2D body-тензоров (без эмбеддингов и выходного тензора) и помечается как
  оценка; bpw и распределение ggml-типов показываются в тултипе строки «Квантование».
- **Границы определения квантования** (без «магических» обещаний): у смешанных квантов (`UD-*-XL`,
  `_L`-варианты) часть весов лежит в более точном типе, поэтому bpw выше эталонного для метки; у семейства
  `gpt-oss` метка `F16`/`Q8_0` описывает не-экспертные веса, а эксперты — `mxfp4`; архитектуры, не
  поддерживаемые оценщиком (например `qwen4exp`), этим изменением не «чинятся» — нераспознанные байты
  показываются отдельно («не учтено N GiB»), а не исчезают молча.
- **GPU**: для опроса `llama-server` должен быть доступен в `PATH`. Роль карт, резервы VRAM и каталог
  обнаруженных устройств — в разделе «Роль карт и каталог GPU» выше.
- **MTP**: переключатель доступен, если в модели есть MTP/nextn-тензоры;
  инфо-панель показывает тип и число доп. токенов за шаг, если удалось распознать.
- **Внешняя MTP-голова**: отдельный файл рядом с моделью (mtp-*, draft-*);
  у него нет встроенного nextn, поэтому тип (draft-mtp / draft-simple) определяет
  сканер по заголовку GGUF, а не по имени. Привязывается по папке — голова и
  основная модель должны лежать в одной папке.
- **Reasoning**: 3-режим (on/off/auto; дефолт нового профиля — auto — runtime решает
  по чат-шаблону).
  Поддержка объясняется отдельно: «модель поддерживает reasoning» (умеет рассуждать),
  «поддерживает preserve» (сохранять след рассуждения в полной истории, не только в последнем ответе),
  «поддерживает effort» (управлять силой/уровнем рассуждения) и «известен список effort» (сервер знает,
  какие уровни — minimal/low/medium/high/xhigh/max — принимает именно этот шаблон). Вердикт «?» означает
  «не определено»: приложение показывает это как факт отсутствия гарантии, а не как эвристику-обещание —
  статический анализ шаблона это приближение, поэтому применяются трёхпозиционные вердикты (да/нет/unknown).
  Бюджет/сообщение активны при on и auto (при off — только `--reasoning off`).
  При `on` и бюджете `0` используется минимальный бюджет 1024 токенов
  (`--reasoning-budget 1024`); при `auto` и `0` — флаг не передаётся. Приложение намеренно не выдаёт
  серверные значения `-1` (без ограничений) и `0` (немедленное завершение thinking): их выбор оставлен
  серверу/шаблону, поэтому в интерфейсе их нет. Для сравнения: по help `--reasoning-budget` семантика
  такая — `-1` = unrestricted (дефолт), `0` = immediate end, `N>0` = бюджет в токенах.
  Сообщение бюджета —
  редактируемый ComboBox: общий список (все модели) или новый ввод.
  Редактирование списка: кнопка «...» рядом с комбобоксом открывает окно,
  где можно добавить/удалить/изменить сообщение (удаление глобальное —
  применяется ко всем моделям). Список живёт в `settings.json` (раздел `ReasonBudgetMessages`).
- **Инструменты (агентская работа)**: сканер оценивает поддержку tool-calls —
  сканирует все `tokenizer.chat_template*` на обработку `tools`/`tool_calls`
  и словарь на спец-токены вида `<tool_call>`. Вердикт (да/нет/неизвестно)
  виден в инфо о модели; при «да» автоматически включается `--jinja`
  (родной chat-шаблон GGUF — сервер передаёт функции и парсит `tool_calls`).
  Ручное переключение `--jinja` запоминается в профиле модели.
- **Алиас**: не приводится к нижнему регистру; разделители сохраняются как в имени
  файла; правленный вручную алиас запоминается за моделью.
- **Строка запуска**: отдельный блок в правой колонке; обновляется по кнопке
  «Собрать команду» (вместе с предупреждениями и оценкой бюджета памяти); одна кнопка
  «Копировать в буфер».
