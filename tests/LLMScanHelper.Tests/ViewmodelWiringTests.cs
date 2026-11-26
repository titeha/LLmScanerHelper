using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Gpu;
using LlmScanHelper.Models.Kv;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.ViewModels;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Проводка MainViewModel (S9): tri-state-вердикты способностей, списки значений из Core,
/// вычисляемый пул контекста, маппинг ToParams, загрузка с невалидными значениями, персистентность,
/// каталог GPU по ролям и пресеты. VM строится в памяти (TestVm.New), реальный GGUF/файлы не нужны.
/// Персистентность новых глобальных полей прогнана на временном файле (см. также
/// SettingsV5RoundtripTests для уровня SettingsStore / по-модельных reasoning-полей).
///
/// Хук UseSettingsStoreForTest не вызывает Load: у new SettingsStore(path) загрузка ленивая, поэтому
/// для чтения сохранённого хранилища либо удерживаем ссылку на инжектанутое хранилище (опрос через
/// отложенный SaveSoon файл не пишет), либо явно call.Load() перед подстановкой во вторую VM.
/// </summary>
public class ViewmodelWiringTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  // ==================== Хелперы ====================

  private static GgufInfo GgufWithCaps(
    CapabilityState reasoning, CapabilityState preserve, CapabilityState effort,
    IReadOnlyList<string>? efforts = null)
  {
    var caps = new ReasoningCapabilities(
      CapabilityVerdict.Of(reasoning, "reasoning_content", "chat_template", ConfidenceLevel.High),
      CapabilityVerdict.Of(preserve, "reasoning_preserve", "chat_template", ConfidenceLevel.High),
      CapabilityVerdict.Of(effort, "reasoning_effort", "chat_template", ConfidenceLevel.Medium),
      efforts ?? Array.Empty<string>(),
      Array.Empty<EvidenceItem>(),
      ConfidenceLevel.High,
      new[] { "chat_template" });
    return new GgufInfo
    {
      Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
      HasReasoning = reasoning == CapabilityState.Yes,
      Reasoning = caps,
    };
  }

  private static GpuDeviceInfo Gpu(string id, string name, int total = 8192, int free = 4096)
    => new() { Id = id, Name = name, TotalMiB = total, FreeMiB = free };

  private static string TempFile() =>
    Path.Combine(Path.GetTempPath(), "llmscan_s9_" + Guid.NewGuid().ToString("N") + ".json");

  // ==================== Способности: tri-state «да/нет/?» (S9 §4.2, §5.6) ====================

  [Fact]
  public void InfoReasoning_да_нет_неизвестно_по_вердикту()
  {
    var yes = TestVm.New(); yes.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Yes, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");
    var no = TestVm.New(); no.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.No, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");
    var unk = TestVm.New(); unk.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");

    Assert.Equal("да", yes.InfoReasoning);
    Assert.Equal("нет", no.InfoReasoning);
    Assert.Equal("?", unk.InfoReasoning);
  }

  [Fact]
  public void InfoPreserving_да_нет_неизвестно()
  {
    var yes = TestVm.New(); yes.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Yes, CapabilityState.Unknown), "a.gguf");
    var no = TestVm.New(); no.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.No, CapabilityState.Unknown), "a.gguf");
    var unk = TestVm.New(); unk.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");

    Assert.Equal("да", yes.InfoPreserving);
    Assert.Equal("нет", no.InfoPreserving);
    Assert.Equal("?", unk.InfoPreserving);
  }

  [Fact]
  public void InfoEffort_список_когда_известен()
  {
    var vm = TestVm.New();
    vm.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Yes, CapabilityState.Unknown, CapabilityState.Yes, new[] { "high", "low" }), "a.gguf");

    Assert.Equal("список: high, low", vm.InfoEffort);
    Assert.True(vm.IsReasoningEffortKnown);
    Assert.Equal("", vm.EffortLockReason);
  }

  [Fact]
  public void InfoEffort_не_определён_когда_поддерживается_но_список_неясен()
  {
    // effort = Yes, но список пуст → «не определён», а не «нет».
    var vm = TestVm.New();
    vm.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Yes, CapabilityState.Unknown, CapabilityState.Yes), "a.gguf");

    Assert.Equal("не определён", vm.InfoEffort);
    Assert.False(vm.IsReasoningEffortKnown);
    Assert.NotEqual("", vm.EffortLockReason);
  }

  [Fact]
  public void InfoEffort_нет_и_неизвестно()
  {
    var no = TestVm.New(); no.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.No), "a.gguf");
    var unk = TestVm.New(); unk.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");

    Assert.Equal("нет", no.InfoEffort);
    Assert.Equal("?", unk.InfoEffort);
  }

  [Fact]
  public void Unknown_не_отображается_как_нет()
  {
    // Контракт С9 (§5.7): Unknown нигде не сводится к «нет» — ни в тексте, ни в enabled.
    var vm = TestVm.New();
    vm.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");

    Assert.Equal("?", vm.InfoReasoning);
    Assert.Equal("?", vm.InfoPreserving);
    Assert.Equal("?", vm.InfoEffort);
    Assert.NotEqual("нет", vm.InfoReasoning);
  }

  [Fact]
  public void Tooltips_содержат_доказательства_не_пустые()
  {
    var vm = TestVm.New();
    vm.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Yes, CapabilityState.No, CapabilityState.Unknown), "a.gguf");

    Assert.NotEqual("", vm.InfoReasoningTooltip);
    Assert.NotEqual("", vm.InfoPreservingTooltip);
    Assert.Contains("reasoning_content", vm.InfoReasoningTooltip);   // маркер из evidence
    Assert.Contains("reasoning_preserve", vm.InfoPreservingTooltip);
  }

  [Fact]
  public void Preserve_Unknown_Даёт_Причину_Блокировки_Но_Не_Сводит_В_нет()
  {
    var vm = TestVm.New();
    vm.RefreshModelInfoForTest(GgufWithCaps(CapabilityState.Unknown, CapabilityState.Unknown, CapabilityState.Unknown), "a.gguf");

    Assert.False(vm.IsReasoningPreserveConfirmed);
    Assert.NotEqual("", vm.PreserveLockReason);
    Assert.Equal("?", vm.InfoPreserving);
  }

  // ==================== KvOptions: 9 значений из Core (D7) ====================

  [Fact]
  public void KvOptions_9_значений_из_Core_в_том_же_порядке()
  {
    var vm = TestVm.New();

    Assert.Equal(9, vm.KvOptions.Length);
    // Источник — Core (KvCacheTypes.Allowed): один каталог на всю программу, без второго списка в VM.
    Assert.Equal(KvCacheTypes.Allowed.ToArray(), vm.KvOptions);
    Assert.Equal(new[] { "f32", "f16", "bf16", "q8_0", "q4_0", "q4_1", "iq4_nl", "q5_0", "q5_1" }, vm.KvOptions);
  }

  [Fact]
  public void KvOptions_Валидный_Значение_В_Каталоге_Невалидный_Нет()
  {
    var vm = TestVm.New();
    Assert.Contains("q8_0", vm.KvOptions);
    Assert.DoesNotContain("q9_9", vm.KvOptions); // любой посторонний тип отброшен — не допустимое значение
  }

  // ==================== Вычисляемый пул контекста (S9 §4.1.3) ====================

  [Fact]
  public void ComputedPoolText_Slots2_Limit32768_Shows_65536()
  {
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.PerSlotLimit;
    vm.Slots = 2;
    vm.PerSlotContextLimit = 32768;

    Assert.Contains("65536", vm.ComputedTotalContextText);
    Assert.Contains("2 × 32768 = 65536", vm.ComputedTotalContextText);
  }

  [Fact]
  public void ComputedPoolText_PropertyChanged_На_Slots_And_PerSlot()
  {
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.PerSlotLimit;
    vm.Slots = 2;
    vm.PerSlotContextLimit = 32768;

    var changed = new List<string>();
    // PropertyName — nullable (то же событие для CollectionChanged): собираем только именованные.
    vm.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName is not null) changed.Add(e.PropertyName);
    };

    vm.Slots = 3;                       // смена слотов → пересчёт подписи
    Assert.Contains("ComputedTotalContextText", changed);

    changed.Clear();
    vm.PerSlotContextLimit = 8192;      // смена лимита → пересчёт подписи
    Assert.Contains("ComputedTotalContextText", changed);
  }

  [Fact]
  public void ComputedPoolText_PoolMode_Empty()
  {
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.TotalPool;
    vm.Slots = 2;
    vm.PerSlotContextLimit = 32768;

    Assert.Equal("", vm.ComputedTotalContextText); // пул вычисляется только в per-slot режиме
  }

  // ==================== B2: блокировка персот-контролов и подписи (UI-паритет) ============

  [Fact]
  public void IsPerSlotLimitMode_По_Режиму()
  {
    var vm = TestVm.New();
    Assert.False(vm.IsPerSlotLimitMode);                          // дефолт TotalPool

    vm.ContextMode = ContextMode.TotalPool;
    Assert.False(vm.IsPerSlotLimitMode);

    vm.ContextMode = ContextMode.PerSlotLimit;
    Assert.True(vm.IsPerSlotLimitMode);

    vm.ContextMode = ContextMode.ModelDefault;
    Assert.False(vm.IsPerSlotLimitMode);
  }

  [Fact]
  public void IsPerSlotLimitMode_PropertyChanged_На_Смене_Режиме()
  {
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.TotalPool;

    var changed = new List<string>();
    vm.PropertyChanged += (_, e) => { if (e.PropertyName is not null) changed.Add(e.PropertyName); };

    vm.ContextMode = ContextMode.PerSlotLimit;   // смена режима → уведомление о вычисляемом свойстве
    Assert.Contains("IsPerSlotLimitMode", changed);
    Assert.Contains("PerSlotModeHint", changed);
  }

  [Fact]
  public void PerSlotModeHint_По_Режиму()
  {
    var vm = TestVm.New();

    vm.ContextMode = ContextMode.TotalPool;
    Assert.Equal("лимит на слот не используется", vm.PerSlotModeHint);

    vm.ContextMode = ContextMode.ModelDefault;
    Assert.Equal("-c и лимит не передаются", vm.PerSlotModeHint);

    vm.ContextMode = ContextMode.PerSlotLimit;
    Assert.Equal("", vm.PerSlotModeHint); // контролы активны — подсказка не нужна
  }

  [Fact]
  public void ComputedPoolText_AutoSlots_PerSlotLimit_Shows_4xN()
  {
    // При auto-слотах (_slots <= 0) сервер считает n_parallel = 4 (server.cpp:126-132).
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.PerSlotLimit;
    vm.Slots = 0;                 // auto-слоты
    vm.PerSlotContextLimit = 1024;

    Assert.Equal("4 × 1024", vm.ComputedTotalContextText);
  }

  [Fact]
  public void ComputedPoolText_AutoSlots_PerSlotLimit_ZeroLimit_Empty()
  {
    // auto-слоты, но лимит на слот не задан → нечего вычислять.
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.PerSlotLimit;
    vm.Slots = 0;
    vm.PerSlotContextLimit = 0;

    Assert.Equal("", vm.ComputedTotalContextText);
  }

  // ==================== Маппинг ToParams: новый параметр → LlamaServerParams/ContextConfig ====================

  [Fact]
  public void ToParams_Конфст_Мапит_Все_Новые_Поля()
  {
    var vm = TestVm.New();
    vm.ContextMode = ContextMode.PerSlotLimit;
    vm.Slots = 2;
    vm.PerSlotContextLimit = 4096;
    vm.UnifiedKv = TriStateFlag.On;
    vm.CacheIdleSlots = TriStateFlag.Off;
    vm.KvOffload = TriStateFlag.On;
    vm.CacheRam = 2048;
    vm.CtxCheckpoints = 8;
    vm.CheckpointMinStep = 4096;

    var p = vm.ToParams();
    var cfg = p.ContextConfig;

    Assert.NotNull(cfg);
    Assert.Equal(ContextMode.PerSlotLimit, cfg.Mode);
    Assert.Equal(2, cfg.Slots);
    Assert.Equal(4096, cfg.PerSlotContextLimit);
    Assert.Equal(TriStateFlag.On, cfg.UnifiedKv);
    Assert.Equal(TriStateFlag.Off, cfg.CacheIdleSlots);
    Assert.Equal(TriStateFlag.On, cfg.KvOffload);
    Assert.Equal(2048, cfg.CacheRam);
    Assert.Equal(8, cfg.CtxCheckpoints);
    Assert.Equal(4096, cfg.CheckpointMinStep);
  }

  [Fact]
  public void ToParams_TriState_Default_Не_Заполняет_Конфиг()
  {
    var vm = TestVm.New(); // дефолты: Default tri-state, null-поля

    var p = vm.ToParams();
    var cfg = p.ContextConfig;
    Assert.NotNull(cfg);

    Assert.Equal(TriStateFlag.Default, cfg.UnifiedKv);
    Assert.Equal(TriStateFlag.Default, cfg.CacheIdleSlots);
    Assert.Equal(TriStateFlag.Default, cfg.KvOffload);
    Assert.Null(cfg.PerSlotContextLimit);
    Assert.Null(cfg.CacheRam);
  }

  // ==================== Загрузка с невалидным KV-типом → не падает (S9 §4.3.12) ====================

  [Fact]
  public void Load_Profile_With_Invalid_KvType_Does_Not_Crash()
  {
    string tmp = TempFile();
    try
    {
      File.WriteAllText(tmp, """
        {
          "SettingsVersion": "5.0",
          "Global": {},
          "PerModel": {
            "W:\\Models\\a.gguf": { "KvK": "banana", "KvV": "nope", "ReasoningPreserve": "On", "ReasoningEffort": "high" }
          }
        }
        """);
      var store = new SettingsStore(tmp);
      store.Load(); // битый/чужой профиль не должен ронять загрузку

      Assert.Single(store.Settings.PerModel.Values);
      var ms = store.Settings.PerModel["W:\\Models\\a.gguf"];
      Assert.Equal("banana", ms.KvK);  // сохраняется как есть в хранилище; VM-дефолт «q8_0» поставит guard при загрузке в VM

      // Guard в VM: невалидное значение не попало бы в рабочий набор (источник истины — каталог Core).
      Assert.DoesNotContain("banana", KvCacheTypes.Allowed);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ==================== Персистентность: roundtrip новых глобальных полей (S9 §4.3) ====================

  [Fact]
  public void Global_NewFields_VM_RoundTrip()
  {
    string tmp = TempFile();
    try
    {
      var vm1 = TestVm.New();
      var store1 = new SettingsStore(tmp);
      vm1.UseSettingsStoreForTest(store1);

      vm1.ContextMode = ContextMode.PerSlotLimit;
      vm1.UnifiedKv = TriStateFlag.On;
      vm1.PerSlotContextLimit = 4096;
      vm1.CacheIdleSlots = TriStateFlag.Off;
      vm1.KvOffload = TriStateFlag.On;
      vm1.CacheRam = 2048;
      vm1.CtxCheckpoints = 4;
      vm1.CheckpointMinStep = 128;

      // FlushPendingSave сохраняет только если есть текущая модель (_currentPath) — иначе SaveNow не вызывается.
      vm1._currentPath = "W:\\Models\\a.gguf";
      vm1.FlushPendingSave(); // синхронно сохранить в temp-файл

      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load(); // инжектор не вызывает Load — грузим явно
      vm2.UseSettingsStoreForTest(store2);

      Assert.Equal(ContextMode.PerSlotLimit, vm2.ContextMode);
      Assert.Equal(TriStateFlag.On, vm2.UnifiedKv);
      Assert.Equal(4096, vm2.PerSlotContextLimit);
      Assert.Equal(TriStateFlag.Off, vm2.CacheIdleSlots);
      Assert.Equal(TriStateFlag.On, vm2.KvOffload);
      Assert.Equal(2048, vm2.CacheRam);
      Assert.Equal(4, vm2.CtxCheckpoints);
      Assert.Equal(128, vm2.CheckpointMinStep);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ==================== Каталог GPU: обнаружение → сохранение → выдача (S9 §4.6) ====================

  [Fact]
  public void Catalog_FirstDetection_Proposes_Role_And_Reserve()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);        // удерживаем ссылку: DetectGpusForTest сохраняет отложенным SaveSoon, пока нет файла
      vm.UseSettingsStoreForTest(store);

      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100", total: 16384) });

      var item = Assert.Single(vm.CatalogItems);
      Assert.True(item.Detected);
      Assert.Equal("compute", item.Role);
      Assert.Equal(0.5, item.ReserveGiB);          // дефолт по роли compute
      Assert.Equal(16384, item.TotalMiB);

      var entry = Assert.Single(store.Settings.Devices);
      Assert.Equal("compute", entry.Role);
      Assert.Equal(0.5, entry.ReserveGiB);
      Assert.False(entry.ReserveEdited);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Catalog_Redetection_Updates_Metrics_No_Duplicate()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100", total: 16384) });

      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100", total: 14336, free: 3000) });

      var item = Assert.Single(vm.CatalogItems); // дубликата нет
      Assert.Equal(14336, item.TotalMiB);         // TotalMiB обновлён
      Assert.True(item.Detected);

      var entry = Assert.Single(store.Settings.Devices);
      Assert.Equal(14336, entry.TotalMiB);
      Assert.NotEqual("", entry.LastSeenUtc);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Catalog_IdChange_SameName_Matched_Not_Duplicated()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100") });

      // Тот же Name, но другой Id (бэкенд поменял порядок перечисления) — сопоставление по Name.
      vm.DetectGpusForTest(new[] { Gpu("CUDA1", "Tesla A100") });

      // Не дубль: запись одна (программный Id записи не переписывается на живой Id бэкенда —
      // это стабильный ключ каталога, поэтому проверяем только отсутствие дубликата).
      Assert.Single(vm.CatalogItems);
      Assert.Single(store.Settings.Devices);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Catalog_Disappeared_Marked_Not_Removed()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100") });

      vm.DetectGpusForTest(Array.Empty<GpuDeviceInfo>()); // карта исчезла

      var item = Assert.Single(vm.CatalogItems); // не удалена молча
      Assert.False(item.Detected);                 // помечена «не обнаружена»

      var entry = Assert.Single(store.Settings.Devices);
      Assert.Equal("Tesla A100", entry.Name);       // запись в каталоге сохранена (резерв юзера)
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Catalog_ReserveEdit_Flags_And_AutoDoesNot_Override()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100", total: 16384) });

      vm.CatalogItems[0].ReserveGiB = 7.0;          // ручная правка резерва
      var entry = Assert.Single(store.Settings.Devices);
      Assert.True(entry.ReserveEdited);
      Assert.Equal(7.0, entry.ReserveGiB);

      // Повторный опрос не переопределяет ручной резерв.
      vm.DetectGpusForTest(new[] { Gpu("CUDA0", "Tesla A100", total: 16384) });
      Assert.Equal(7.0, vm.CatalogItems[0].ReserveGiB);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ==================== Пресеты: роль-ориентированный выбор (S9 §4.6.21) ====================

  [Fact]
  public void Preset_ComputeOnly_Selects_By_Role_From_Catalog()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[]
      {
        Gpu("CUDA0", "Tesla A100"),       // compute
        Gpu("CUDA1", "NVIDIA GeForce RTX 3060"), // desktop
      });

      vm.PresetComputeOnlyCommand.Execute(null);

      Assert.Equal("CUDA0", vm.DevicesText);
      Assert.Equal("", vm.PresetsLockedReason); // устройство выбрано — причина пустая
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Preset_ComputeOnly_UnknownRole_Does_Not_Silently_Substitute()
  {
    string tmp = TempFile();
    try
    {
      var vm = TestVm.New();
      var store = new SettingsStore(tmp);
      vm.UseSettingsStoreForTest(store);
      vm.DetectGpusForTest(new[] { Gpu("VULKAN0", "Some Weird Coprocessor") }); // роль Unknown

      vm.PresetComputeOnlyCommand.Execute(null);

      Assert.Equal("", vm.DevicesText);                       // устройство не подставлено молча
      Assert.NotEqual("", vm.PresetsLockedReason);            // причина видна
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ==================== Контракт Q2: budget = 0 → политика приложения (регрессия) ====================

  private static string BuildReasoning(string mode, int budget)
    => LlamaServerCommandBuilder.Build(
      new LlamaServerParams { ReasoningMode = mode, ReasonBudget = budget, DevicesText = "" },
      new GgufInfo { Arch = "llama", BlockCount = 48, HasReasoning = true },
      ModelPath);

  [Fact]
  public void Q2_On_WithZeroBudget_Emits_Minimum_1024()
  {
    string cmd = BuildReasoning("on", 0);
    Assert.Contains("--reasoning-budget 1024", cmd);
  }

  [Fact]
  public void Q2_Auto_WithZeroBudget_Emits_No_Flag()
  {
    string cmd = BuildReasoning("auto", 0);
    Assert.DoesNotContain("--reasoning-budget", cmd);
  }
}
