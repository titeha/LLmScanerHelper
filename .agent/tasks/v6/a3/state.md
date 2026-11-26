# A3 — state
- Ветка: v6/A3, base: 1c91bbd (HEAD v6/A2, v6/work отсутствует)
- Baseline: build — см. s1; test CommandValidationTests — см. s1 (зелёный до изменений)

| Подшаг | Commit | Проверка | Результат |
|---|---|---|---|
| s1 | ff2ed3b | grep правило, читать fit.cpp, тесты, baseline | rule в CommandValidation.cs; fit.cpp:264-265 throw, 975-976 catch→LOG_WRN; baseline CommandValidationTests 77/0 |
| s2 | 14aab39 | dotnet build -c Debug | 0 ошибок, 0 предупреждений |
| s3 | ce5bbe0 | dotnet test CommandValidationTests | 77 пройдено, 0 упало |
| s4 | ce5bbe0 | полный build + полный test | build 0/0, test 625/0 |

- Полный build: 0 ошибок, 0 предупреждений (s4)
- Полный test: 625 пройдено, 0 упало (s4)
- Отклонения от task.md: <нет>
- Изменения контракта тестов: <да — см. обоснование ниже>

## Факты s1 (разведка)

- Правило: `RuleFitSplitMode` в `Core/.../Command/CommandValidation.cs`.
  - строка 38: `const string FitWithSplitModeTensor = "FitWithSplitModeTensor"`
  - строка 55: `All` — присутствует
  - строка 75: `Catalog` — `(Error, "AUTO (--fit on) + split-mode tensor (сервер упадёт)")`
  - строка 193-199: тело правила, severity `Error`, текст «сервер упадёт»
- Тесты (`tests/.../CommandValidationTests.cs`):
  - строка 60: `[InlineData(FitWithSplitModeTensor, Error)]` — таблица «код→severity»
  - строки 276-311: `FitWithSplitModeTensor_AutoAndTensor_FiresError`,
    `FitWithSplitModeTensor_ManualAndTensor_NoError`, `FitWithSplitModeTensor_AutoAndNonTensor_NoFinding`
- fit.cpp (llama.cpp 0.9.0, `W:\Projects\Windows\llama\llama.cpp\common\fit.cpp`):
  - строки 264-265: `if (mparams->split_mode == LLAMA_SPLIT_MODE_TENSOR) { throw common_params_fit_exception("llama_params_fit is not implemented for SPLIT_MODE_TENSOR, abort"); }`
  - строки 975-976: catch → `LOG_WRN("%s: failed to fit params to free device memory: %s\n", __func__, e.what());`
  - Итог: сервер не падает; в логе: `failed to fit params to free device memory: llama_params_fit is not implemented for SPLIT_MODE_TENSOR, abort`

## Обоснование смены контракта тестов (MANUAL-кейс)

- Сейчас `FitWithSplitModeTensor_ManualAndTensor_NoError` уже проверяет, что MANUAL не триггерит
  правило (rule-agnostic — правило срабатывает только при ModeIndex==0). Смена severity Error→Warning
  не ломает этот тест: он проверяет отсутствие rule с конкретным id, а не severity.
- Таблица «код→severity» строка 60 должна измениться Error→Warning (требование task.md s2/s3).
- Это не «ослабление» теста: severity меняется в соответствии с фактическим поведением llama.cpp 0.9.0.
