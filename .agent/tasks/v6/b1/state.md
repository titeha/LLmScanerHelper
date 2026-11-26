# B1 — state

- Ветка: v6/B1, base: 8b80fda (HEAD v6/A4 — ветки v6/work нет, базировался из текущего HEAD)
- Baseline: build `dotnet build -c Debug` → 0 ошибок / 0 предупреждений;
  `ContextKvCommandTests` → 30 пройдено / 0 упало (до добавления B1);
  `dotnet test -c Debug` (полный) → 625 пройдено / 0 упало — это и есть зелёная точка
  до v6-изменений в B1 (628 после +3 новых B1-тестов, из которых 3 красные).

| Подшаг | Commit | Проверка | Результат |
|---|---|---|---|
| s1 | cf9113e | красные тесты (a/b/c) | 3 FAIL (ожидаемо) → переход к s2 |
| s2 | 6ce300b | b1-тесты a-c зелёные; build 0/0 | 33/33 в группе, build 0/0 |
| s3 | 6ce300b | полный test | 628/0, число ≥ baseline (625) |
| s4 | a1d3b78 | build green + чтение диффа docs | 0/0, дифф прочитан |
| s5 |  | полный build 0/0 + test | build 0/0; test 628/0 |

### s5 — финал
- `dotnet build -c Debug` → 0 ошибок / 0 предупреждений.
- `dotnet test -c Debug` → 628 пройдено, 0 упало (≥ baseline 625).
- §6 (свойство не обнуляется): `_perSlotContextLimit` в `BuildContextConfig` только читается
  (строки 286/299), никогда не обнуляется → переключение TotalPool → PerSlotLimit → TotalPool
  сохраняет значение. Проверено чтением кода (не требует отдельного теста).
- Отклонений от task.md: нет. Изменения контракта тестов: 3 (обоснованы в s3). Скоуп: только
  разрешённые файлы (Core builder + VM + тесты + README/ToolTips/memo). XAML, CommandValidation,
  SettingsStore не тронуты.

### s1 — красные тесты (эмиссия по режиму)
Добавлены 3 теста в `ContextKvCommandTests.cs`:
- `B1_TotalPool_PerSlotLimit_NotEmitted` (a): TotalPool + Context=262144 + PerSlot=1024 →
  `-c` есть, `--kv-unified-per-slot` нет. **КРАСНЫЙ** (текущий билдер эмитит оба флага).
- `B1_PerSlotLimit_NoCtxSize` (b): PerSlotLimit + PerSlot=65536 → `--kv-unified-per-slot` есть,
  `-c` нет. **КРАСНЫЙ** (текущий билдер эмитит `-c 65536` из ComputedTotalContext).
- `B1_ModelDefault_NoContextFlags` (c): ModelDefault + PerSlot=1024 → ни `-c`, ни per-slot.
  **КРАСНЫЙ** (текущий билдер эмитит `--kv-unified-per-slot 1024` независимо от режима).

Вывод: 3 FAIL (B1_ModelDefault, B1_TotalPool, B1_PerSlotLimit), остальные 30 pass.

### s2 — исправление
- `LlamaServerCommandBuilder`: `ctxSize = cc.TotalContext` (убрана ветка ComputedTotalContext);
  `--kv-unified-per-slot` эмитится только при `Mode == PerSlotLimit` (защита на любом пути —
  приёмка M1–M4 тестирует билдер напрямую, «отказное основание» требует запрета на любой путь).
- `MainViewModel.BuildContextConfig`: `perSlot` только при `_contextMode == PerSlotLimit`; значение
  свойства `_perSlotContextLimit` не обнуляется.
- 3 существующих теста записывали старое (баговое) F1-поведение → обновлены (смен контракта,
  s3). B1-тесты a-c → зелёные; build 0/0.

### s3 — регрессия и «смены контракта»
Прогнан `ContextKvCommandTests` + `BuildCommandTests` + полный `dotnet test -c Debug`:
**628 пройдено, 0 упало** (baseline 625 + 3 новых B1). Число тестов не уменьшилось.
Обновлено 3 теста (переименованы, логика под новую политику):

| Тест | Было | Стало | Почему (план §2.4) |
|---|---|---|---|
| `Case3_Slots2_PerSlotLimit32768_EmitsC_ComputedPool` → `_NoCtxSize` | `-c 65536` был | `Assert.DoesNotContain("-c ")` | F1: PerSlotLimit эмитил вычисляемый -c; B1 — сервер считает пул сам |
| `Case4_Slots4_PerSlotLimit8192_ComputedPoolAndWarning` | `-c 32768` был | `Assert.DoesNotContain("-c ")` | то же; ComputedTotalContext/предупреждение сохранены |
| `PerSlotLimit_EmitsC_ComputedPool` → `PerSlotLimit_NoCtxSize_EvenWithSlots` | `-c 65536` был | `DoesNotContain("-c ")` | то же; явный -c только через TotalContext (см. `PerSlotLimit_WithExplicitC_EmitsC`, без изменений) |

Отклонений от task.md: нет. Изменения контракта тестов: 3 (обоснованы выше). `BuildCommandTests`
не тронут (line 48 `-c 32768` — legacy TotalPool, не пересается с B1).
