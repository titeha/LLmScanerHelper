# C3 — state

- Ветка: `v6/C3`, base: `v6/B4` (HEAD; `v6/work` отсутствует в репозитории)
- Baseline: build **0/0**, test **643 пройдено, 0 упало** (зафиксировано до первого изменения)
- Итоговый коммит: `596d8f0` `v6/C3/s2: тесты — красный каталог проводки ModelSettings (19 полей F6) + roundtrip-хелпер`

## Инвентаризация полей `ModelSettings` (подшаг s1)

`ModelSettings` (`Core/LlmScanHelper.Core/Settings/SettingsStore.cs`), F6-блок — строки 127–153.
Столбцы: `читается` = есть ли присваивание поля в `ApplyModelProfile()`
(`MainViewModel.Model.cs`); `пишется` = есть ли присваивание в `FillModelSettings()`
(`MainViewModel.Persistence.cs`).

| Поле | Тип | Читается (ApplyModelProfile) | Пишется (FillModelSettings) |
|---|---|---|---|
| `Mode` | `ContextMode` | ❌ | ❌ |
| `PerSlotContextLimit` | `int?` | ❌ | ❌ |
| `KvOffload` | `TriStateFlag` | ❌ | ❌ |
| `CacheRamMiB` | `int?` | ❌ | ❌ |
| `CacheIdleSlots` | `TriStateFlag` | ❌ | ❌ |
| `Batch` | `int` | ❌ | ❌ |
| `UBatch` | `int` | ❌ | ❌ |
| `Slots` | `int` | ❌ | ❌ |
| `Threads` | `int` | ❌ | ❌ |
| `SamplingEnabled` | `bool` | ❌ | ❌ |
| `Temp` | `double` | ❌ | ❌ |
| `TopK` | `int` | ❌ | ❌ |
| `TopP` | `double` | ❌ | ❌ |
| `MinP` | `double` | ❌ | ❌ |
| `RepeatPenalty` | `double` | ❌ | ❌ |
| `RepeatLastN` | `int` | ❌ | ❌ |
| `PresencePenalty` | `double` | ❌ | ❌ |
| `FrequencyPenalty` | `double` | ❌ | ❌ |
| `Seed` | `int` | ❌ | ❌ |

**Вывод:** все 19 полей F6-блока НЕ проводятся — ни в чтение (`ApplyModelProfile` их не
читает), ни в запись (`FillModelSettings` их не пишет). Это и есть дефект F6. Для сравнения:
другие поля `ModelSettings` (Alias, Context, KvK, Draft*, Reasoning*, Mmproj* и т.д.) проводятся
в обеих направлениях — в этот каталог они не входят (не относятся к F6).

## Подшаги

| Подшаг | Commit | Проверка | Результат |
|---|---|---|---|
| s1 | — | build + test | pass (baseline 643/0) |
| s2 | 596d8f0 | `ModelSettingsWiringTests` красный | 19/19 красный (не проводятся) |
| s3 | 596d8f0 | roundtrip-хелпер + тест красный | хелпер полный цикл, тест красный |
| s4 | 596d8f0 | build 0/0, test green + новый красный | build 0/0; suite 662 (643 green, 19 красный) |

s2/s3/s4 объединены в один коммит: все подшаги лежат в одном файле `ModelSettingsWiringTests.cs`
(каталог + roundtrip-хелпер + финальный тест) — разделение на отдельные коммиты было бы искусственным.

## Отклонения от task.md

- Список полей расширен до всех 19 полей F6-блока (`SettingsStore.cs` строки ~130–163), а не
  только первых пяти из описания дефекта — это требуется критерием приёмки «все поля».
- Проверка READ (`ApplyModelProfile`) и WRITE (`FillModelSettings`) выполнена reflection, так как
  оба метода private, а править VM-файлы (разрешено только чтение) скопом запрещено. Хелпер
  `LoadProfile` повторяет `LoadModelAsync` (ставит `_gguf`/`_currentPath`), чтобы `BuildCommand`
  собрал реальную команду, а не плейсхолдер «выбери модель».

## Изменения контракта тестов

- Нет. Существующие 643 теста не тронуты, все зелёные. Новый каталог — 19 новых тест-слотов
  (`ModelSettingsWiringTests.ModelSettings_Fields_AreWired`, Theory по 19 полям).

> Тест `ModelSettingsWiringTests.ModelSettings_Fields_AreWired` — **ожидаемо красный до C1/C2**.
> Он «озеленеет» после проводки в C1/C2.
