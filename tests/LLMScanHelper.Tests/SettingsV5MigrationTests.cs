using System.IO;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.Tests.Fixtures;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Миграция v4 → v5: явные шаги, сохранность полей, мосты резервов, partial-порча, чужая версия.
/// Все файлы — только временные (стоп-условия §11: реальный settings.json пользователя не трогаем).
/// </summary>
public class SettingsV5MigrationTests
{
  private static string TempFile() =>
    Path.Combine(Path.GetTempPath(), "llmscan_v5_" + Guid.NewGuid().ToString("N") + ".json");

  private static void Write(string tmp, string json) => File.WriteAllText(tmp, json);

  // ---- 1. Полный цикл v4 → загрузка → сохранение → повторная загрузка (тест §5.2 / п.2) ----

  [Fact]
  public void FullCycle_RichV4_LosesNothing()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.RichV4WithReserves());

      var store = new SettingsStore(tmp);
      store.Load();

      // Каталоги из ModelsRoot (мостик #1).
      Assert.Single(store.Settings.Catalogs);
      Assert.Equal("W:\\LLStudio\\Models", store.Settings.Catalogs[0]);
      Assert.Null(store.Settings.ModelsRoot);   // мостик обнулён

      // Версия поднята.
      Assert.Equal("5.1", store.Settings.SettingsVersion);

      // Резервы перенесены в новые поля, мосты null.
      Assert.Equal(0.5, store.Settings.Global.ReserveComputeGiB);
      Assert.Equal(3.0, store.Settings.Global.ReserveDesktopGiB);
      Assert.Null(store.Settings.Global.ReserveV100GiB);
      Assert.Null(store.Settings.Global.ReserveRtxGiB);

      // Профили на месте.
      var qwen = store.Settings.PerModel["W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf"];
      Assert.Equal("Qwen3-VL-4B", qwen.Alias);
      Assert.Equal(16384, qwen.Context);
      Assert.Equal("q8_0", qwen.KvK);
      Assert.Equal("q4_0", qwen.KvV);
      Assert.True(qwen.MtpChecked);
      Assert.Equal(5, qwen.DraftMax);
      Assert.Equal("on", qwen.ReasoningMode);   // ReasoningChecked true → "on"
      Assert.Null(qwen.ReasoningChecked);
      Assert.True(qwen.UseJinja);
      Assert.Equal("W:\\LLStudio\\Models\\mmproj-qwen3.gguf", qwen.MmprojPath);
      Assert.True(qwen.MmprojEnabled);

      // Sampling переносится в профиль модели (F6): дефолты модели забиты из Global.
      Assert.True(qwen.SamplingEnabled);
      Assert.Equal(0.7, qwen.Temp);
      Assert.Equal(30, qwen.TopK);
      // Нагрузка переносится в профиль: Slots/Threads из Global забиты в модель.
      Assert.Equal(2, qwen.Slots);
      Assert.Equal(8, qwen.Threads);

      // Повторное сохранение + загрузка без потерь.
      store.Save(store.Settings);
      var store2 = new SettingsStore(tmp);
      store2.Load();
      Assert.Equal(0.5, store2.Settings.Global.ReserveComputeGiB);
      Assert.Equal(3.0, store2.Settings.Global.ReserveDesktopGiB);
      var qwen2 = store2.Settings.PerModel["W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf"];
      Assert.Equal("on", qwen2.ReasoningMode);
      Assert.Equal(5, qwen2.DraftMax);

      // После миграции мосты резервов в файле больше не пишутся (новые имена присутствуют).
      string saved = File.ReadAllText(tmp);
      Assert.DoesNotContain("ReserveV100GiB", saved);
      Assert.DoesNotContain("ReserveRtxGiB", saved);
      Assert.Contains("\"ReserveComputeGiB\"", saved);
      Assert.Contains("\"ReserveDesktopGiB\"", saved);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 2. ReasoningChecked (bool) → ReasoningMode (тест §6 / п.3) ----

  [Fact]
  public void Migrates_ReasoningChecked_To_ReasoningMode()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.RichV4WithReserves());
      var store = new SettingsStore(tmp);
      store.Load();

      var on = store.Settings.PerModel["W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf"];
      var off = store.Settings.PerModel["W:\\LLStudio\\Models\\gpt-oss-20b.Q4_K_M.gguf"];

      Assert.Equal("on", on.ReasoningMode);
      Assert.Null(on.ReasoningChecked);
      Assert.Equal("off", off.ReasoningMode);
      Assert.Null(off.ReasoningChecked);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 3. Резервы: дефолты из AppDefaults, когда мостов нет (тест §6 / п.10) ----

  [Fact]
  public void Without_Reserves_Uses_AppDefaults()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.RichV4WithoutReserves());
      var store = new SettingsStore(tmp);
      store.Load();

      Assert.Equal(AppDefaults.SafeReserveComputeGiB, store.Settings.Global.ReserveComputeGiB);
      Assert.Equal(AppDefaults.SafeReserveDesktopGiB, store.Settings.Global.ReserveDesktopGiB);
      Assert.Null(store.Settings.Global.ReserveV100GiB);
      Assert.Null(store.Settings.Global.ReserveRtxGiB);

      // Режим раскладки MANUAL (ModeIndex=1) сохранён.
      Assert.Equal(1, store.Settings.Global.ModeIndex);
      Assert.Equal(33, store.Settings.Global.ManualNgl);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 4. Мосты резервов: строгая проверка контракта (§5.10) ----

  [Fact]
  public void Reserve_Bridges_Work_As_Contract()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, """
        {
          "SettingsVersion": "4.0",
          "Global": { "ReserveV100GiB": 0.5, "ReserveRtxGiB": 3.0 }
        }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      Assert.Equal(0.5, store.Settings.Global.ReserveComputeGiB);
      Assert.Equal(3.0, store.Settings.Global.ReserveDesktopGiB);
      Assert.Null(store.Settings.Global.ReserveV100GiB);
      Assert.Null(store.Settings.Global.ReserveRtxGiB);

      store.Save(store.Settings);
      string saved = File.ReadAllText(tmp);
      Assert.DoesNotContain("ReserveV100GiB", saved);
      Assert.DoesNotContain("ReserveRtxGiB", saved);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 5. Миграция — явная и тестируема отдельно от Load() (§5.6 / A3) ----

  [Fact]
  public void Migrate4To5_Is_Explicit_Step()
  {
    var s = new AppSettings
    {
      SettingsVersion = "4.0",
      Global = new GlobalParams { ReserveV100GiB = 1.25, ReserveRtxGiB = 2.5 }
    };

    // Вызываем сам шаг миграции, минуя Load().
    SettingsMigrations.MigrateCatalogs(s);
    SettingsMigrations.MigrateReasoning(s);
    SettingsMigrations.Migrate4To5(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("5.1", s.SettingsVersion);
    Assert.Equal(1.25, s.Global.ReserveComputeGiB);
    Assert.Equal(2.5, s.Global.ReserveDesktopGiB);
    Assert.Null(s.Global.ReserveV100GiB);
    Assert.Null(s.Global.ReserveRtxGiB);
  }

  [Fact]
  public void Migration_Order_Is_Fixed_Catalogs_Then_Reasoning()
  {
    var s = new AppSettings
    {
      SettingsVersion = "4.0",
      ModelsRoot = "W:\\Models",
      PerModel = new()
      {
        ["W:\\Models\\a.gguf"] = new ModelSettings { ReasoningChecked = true }
      }
    };

    // Порядок как в Load: сначала каталоги, потом reasoning, потом per-model.
    SettingsMigrations.MigrateCatalogs(s);
    SettingsMigrations.MigrateReasoning(s);
    SettingsMigrations.Migrate4To5(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("W:\\Models", s.Catalogs[0]);
    Assert.Null(s.ModelsRoot);
    Assert.Equal("on", s.PerModel["W:\\Models\\a.gguf"].ReasoningMode);
  }

  // ---- 6. Идемпотентность (§6 / Critic C п.4) ----

  [Fact]
  public void Migrate4To5_Idempotent_On_Already_Migrated()
  {
    var s = new AppSettings
    {
      SettingsVersion = "5.0",
      Global = new GlobalParams
      {
        ReserveComputeGiB = 0.75,
        ReserveDesktopGiB = 2.0,
        // мостов нет — как у уже мигрированного файла
      }
    };

    SettingsMigrations.MigrateCatalogs(s);
    SettingsMigrations.MigrateReasoning(s);
    SettingsMigrations.Migrate4To5(s);
    SettingsMigrations.MigratePerModel(s);
    SettingsMigrations.MigrateCatalogs(s);
    SettingsMigrations.MigrateReasoning(s);
    SettingsMigrations.Migrate4To5(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("5.1", s.SettingsVersion);
    Assert.Equal(0.75, s.Global.ReserveComputeGiB);
    Assert.Equal(2.0, s.Global.ReserveDesktopGiB);
  }

  // ---- 7. «Команда старого профиля не изменилась» (§5.4 / A1) ----

  [Fact]
  public void Old_Profile_Command_Unchanged_After_Migration()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.RichV4WithReserves());

      var store = new SettingsStore(tmp);
      store.Load();

      // Строим LlamaServerParams из МИГРИРОВАННЫХ настроек (маппинг как в VM).
      var gp = store.Settings.Global;
      var migratedParams = new LlamaServerParams
      {
        ReserveComputeGiB = gp.ReserveComputeGiB,
        ReserveDesktopGiB = gp.ReserveDesktopGiB,
        DevicesText = gp.Devices,
        ModeIndex = gp.ModeIndex,
        SplitMode = gp.SplitMode,
        ManualNgl = gp.ManualNgl,
        Slots = gp.Slots,
        Context = store.Settings.PerModel["W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf"].Context,
        KvK = "q8_0",
        KvV = "q4_0",
      };

      // Baseline — те же исходные значения резервов «вручную» (до миграции).
      var baselineParams = new LlamaServerParams
      {
        ReserveComputeGiB = 0.5,   // было ReserveV100GiB (V100) в v4
        ReserveDesktopGiB = 3.0,    // было ReserveRtxGiB (RTX) в v4
        DevicesText = "CUDA0,CUDA1",
        ModeIndex = 0,
        SplitMode = "layer",
        ManualNgl = 0,
        Slots = 2,
        Context = 16384,
        KvK = "q8_0",
        KvV = "q4_0",
      };

      string modelPath = "W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf";
      var migratedCmd = LlamaServerCommandBuilder.Build(migratedParams, null, modelPath);
      var baselineCmd = LlamaServerCommandBuilder.Build(baselineParams, null, modelPath);

      // Команда одинакова: миграция не изменила резервы → строка совпадает 1 в 1.
      Assert.Equal(baselineCmd, migratedCmd);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 8. Частичная порча PerModel (§4.4 п.15) ----

  [Fact]
  public void Partial_Corruption_PerModel_Keeps_Global()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.PartialCorruptionPerModel());
      var store = new SettingsStore(tmp);
      store.Load();

      // Глобальные спасены.
      Assert.Equal("127.0.0.1", store.Settings.Global.Host);
      Assert.Equal(9999, store.Settings.Global.Port);
      Assert.Equal(5, store.Settings.Global.Slots);
      // PerModel пуст (битая часть потеряна), но приложение не упало и не ушло в .bad.
      Assert.True(store.Settings.PerModel.Count == 0);
      // Файл НЕ переведён в .bad — спасли корень.
      Assert.False(File.Exists(tmp + ".bad"));
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 9. Битый корень → .bad + дефолты, без исключения (§5.7) ----

  [Fact]
  public void Broken_Root_GoesTo_Bad_Defaults()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.BrokenRoot());
      var store = new SettingsStore(tmp);
      store.Load();   // не должен бросить

      Assert.Equal("5.1", store.Settings.SettingsVersion); // дефолт
      Assert.True(store.Settings.PerModel.Count == 0);
      // Корень бит — файл уведён в .bad (существующее поведение).
      Assert.True(File.Exists(tmp + ".bad"));
    }
    finally
    {
      if (File.Exists(tmp + ".bad")) File.Delete(tmp + ".bad");
      if (File.Exists(tmp)) File.Delete(tmp);
    }
  }

  // ---- 10. Чужая новее версия — не роняем, не понижаем (§4.1 п.2 / A4) ----

  [Fact]
  public void Future_Version60_DoesNotCrash_NorDowngrade()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.FutureVersion60());
      var store = new SettingsStore(tmp);
      store.Load();   // не должен бросить

      Assert.True(store.LoadedFromNewerVersion);
      // Версия не понижена до 5.1 и не мигрирована.
      Assert.Equal("6.0", store.Settings.SettingsVersion);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Missing_Version_Triggers_Migration()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.EmptyObject());
      var store = new SettingsStore(tmp);
      store.Load();

      // Отсутствие версии → миграция до 5.1.
      Assert.Equal("5.1", store.Settings.SettingsVersion);
      Assert.False(store.LoadedFromNewerVersion);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 11. Регистронезависимость ключей PerModel после загрузки (§4.4 п.17) ----

  [Fact]
  public void PerModel_Keys_CaseInsensitive_After_Load()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, """
        {
          "SettingsVersion": "5.0",
          "PerModel": { "W:\\Models\\A.gguf": { "KvK": "q4_0" } }
        }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      Assert.True(store.Settings.PerModel.ContainsKey("w:\\models\\a.gguf"));
      Assert.True(store.Settings.PerModel.ContainsKey("W:\\Models\\A.GGUF"));
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 12. Недопустимый KV-тип не подменяется молча (§4.2 п.8 / Critic C п.3) ----

  [Fact]
  public void Invalid_KvType_Is_Not_Silently_Replaced()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, """
        {
          "SettingsVersion": "5.0",
          "PerModel": { "W:\\Models\\a.gguf": { "KvK": "q9_9" } }
        }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      // Значение сохранено как есть, на валидацию S3 — не подменяем.
      Assert.Equal("q9_9", store.Settings.PerModel["W:\\Models\\a.gguf"].KvK);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 13. JSON-массив вместо объекта — не роняем (§6) ----

  [Fact]
  public void Json_Array_Instead_Of_Object_DoesNotCrash()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, SettingsV4Samples.JsonArrayInsteadOfObject());
      var store = new SettingsStore(tmp);
      store.Load();   // не должен бросить
      Assert.Equal("5.1", store.Settings.SettingsVersion);
    }
    finally
    {
      if (File.Exists(tmp + ".bad")) File.Delete(tmp + ".bad");
      if (File.Exists(tmp)) File.Delete(tmp);
    }
  }

  // ---- 14. MigratePerModel: перенос глобальными дефолтами в по-модельные поля (F6) ----

  [Fact]
  public void MigratePerModel_Bakes_Global_Into_Untouched_Models()
  {
    var s = new AppSettings
    {
      SettingsVersion = "5.0",
      Global = new GlobalParams
      {
        Batch = 1024,
        Slots = 4,
        Threads = 12,
        SamplingEnabled = true,
        Temp = 0.6,
        TopK = 25,
      },
      PerModel = new()
      {
        // Профиль без явных переносимых полей — дефолты → забиваем из Global.
        ["W:\\Models\\a.gguf"] = new ModelSettings(),
        // Профиль с уже заданными значениями — не трогаем.
        ["W:\\Models\\b.gguf"] = new ModelSettings { Batch = 4096, Slots = 2, Threads = 6 }
      }
    };

    SettingsMigrations.MigrateCatalogs(s);
    SettingsMigrations.MigrateReasoning(s);
    SettingsMigrations.Migrate4To5(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("5.1", s.SettingsVersion);

    var a = s.PerModel["W:\\Models\\a.gguf"];
    Assert.Equal(1024, a.Batch);
    Assert.Equal(4, a.Slots);
    Assert.Equal(12, a.Threads);
    Assert.True(a.SamplingEnabled);
    Assert.Equal(0.6, a.Temp);
    Assert.Equal(25, a.TopK);

    // Индивидуальные значения b не затронуты.
    var b = s.PerModel["W:\\Models\\b.gguf"];
    Assert.Equal(4096, b.Batch);
    Assert.Equal(2, b.Slots);
    Assert.Equal(6, b.Threads);
  }

  [Fact]
  public void MigratePerModel_Idempotent_ReRun_NoChange()
  {
    var s = new AppSettings
    {
      SettingsVersion = "5.1",
      Global = new GlobalParams { Batch = 1024, Slots = 4 },
      PerModel = new()
      {
        ["W:\\Models\\a.gguf"] = new ModelSettings { Batch = 1024, Slots = 4, Threads = 12 }
      }
    };

    SettingsMigrations.MigratePerModel(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("5.1", s.SettingsVersion);
    Assert.Equal(1024, s.PerModel["W:\\Models\\a.gguf"].Batch);
    Assert.Equal(4, s.PerModel["W:\\Models\\a.gguf"].Slots);
  }

  // ---- 15. GetOrCreateModel: новые модели наследуют глобальный шаблон (F6) ----

  [Fact]
  public void GetOrCreateModel_Initiates_New_Model_From_Global_Template()
  {
    string tmp = TempFile();
    try
    {
      // Глобальные дефолты юзера (после F6 — шаблон для новых моделей).
      Write(tmp, """
        {
          "SettingsVersion": "5.1",
          "Global": { "Batch": 1024, "Slots": 4, "Threads": 12, "SamplingEnabled": true, "Temp": 0.6 }
        }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      // Новая модель (отсутствует в PerModel) берёт дефолты из Global.
      var ms = store.GetOrCreateModel("W:\\Models\\new.gguf");
      Assert.Equal(1024, ms.Batch);
      Assert.Equal(4, ms.Slots);
      Assert.Equal(12, ms.Threads);
      Assert.True(ms.SamplingEnabled);
      Assert.Equal(0.6, ms.Temp);

      // Повторный запрос того же пути не пересоздаёт профиль.
      var same = store.GetOrCreateModel("W:\\Models\\new.gguf");
      Assert.Same(ms, same);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- 16. C2: существующий профиль не перезаписывается Global (контекст/KV поля) ----

  // Существующие тесты покрывали только скаляры Batch/Slots/Threads. C2 фиксирует то же
  // для полей контекста/KV (Mode/PerSlotContextLimit/KvOffload/CacheIdleSlots), где «не задано»
  // = TotalPool / null / TriStateFlag.Default: явные значения профиля должны сохраниться.
  [Fact]
  public void MigratePerModel_DoesNotOverwrite_Explicit_Context_Kv_Fields() // приёмка (b)
  {
    var s = new AppSettings
    {
      SettingsVersion = "5.0",
      Global = new GlobalParams
      {
        Mode = ContextMode.PerSlotLimit,
        PerSlotContextLimit = 1024,
        Slots = 4,
        KvOffload = TriStateFlag.On,
        CacheIdleSlots = TriStateFlag.On,
      },
      PerModel = new()
      {
        // Профиль явно задает контекст/KV — Global его не должен перезаписать.
        ["W:\\Models\\explicit.gguf"] = new ModelSettings
        {
          Mode = ContextMode.ModelDefault,
          PerSlotContextLimit = 64944,
          KvOffload = TriStateFlag.Off,
          CacheIdleSlots = TriStateFlag.Off,
          Slots = 2,
        }
      }
    };

    SettingsMigrations.MigratePerModel(s);

    var m = s.PerModel["W:\\Models\\explicit.gguf"];
    Assert.Equal(ContextMode.ModelDefault, m.Mode);          // не PerSlotLimit из Global
    Assert.Equal(64944, m.PerSlotContextLimit);              // не 1024 из Global
    Assert.Equal(TriStateFlag.Off, m.KvOffload);             // не On из Global
    Assert.Equal(TriStateFlag.Off, m.CacheIdleSlots);        // не On из Global
    Assert.Equal(2, m.Slots);                                // скаляр тоже на месте
  }

  // ---- 17. C2: идемпотентность для полей контекста/KV ----

  // Приёмка (c): повторный вызов ApplyGlobalDefaultsToModel для того же профиля не меняет
  // его значения — даже когда Global задан не-дефолтными значениями контекста/KV.
  [Fact]
  public void ApplyGlobalDefaultsToModel_Idempotent_Context_Kv_Fields() // приёмка (c)
  {
    var g = new GlobalParams
    {
      Mode = ContextMode.PerSlotLimit,
      PerSlotContextLimit = 512,
      KvOffload = TriStateFlag.On,
      CacheRamMiB = 2048,
      CacheIdleSlots = TriStateFlag.On,
      Batch = 1024,
      Temp = 0.5,
    };
    var ms = new ModelSettings(); // все поля на дефолте → первый вызов копирует всё

    SettingsMigrations.ApplyGlobalDefaultsToModel(ms, g);

    // Зафиксируем результат первого вызова.
    var mode = ms.Mode;
    var perSlot = ms.PerSlotContextLimit;
    var kv = ms.KvOffload;
    var cache = ms.CacheRamMiB;
    var idle = ms.CacheIdleSlots;
    var batch = ms.Batch;
    var temp = ms.Temp;

    // Второй вызов — ничего не должен изменить.
    SettingsMigrations.ApplyGlobalDefaultsToModel(ms, g);

    Assert.Equal(mode, ms.Mode);
    Assert.Equal(perSlot, ms.PerSlotContextLimit);
    Assert.Equal(kv, ms.KvOffload);
    Assert.Equal(cache, ms.CacheRamMiB);
    Assert.Equal(idle, ms.CacheIdleSlots);
    Assert.Equal(batch, ms.Batch);
    Assert.Equal(temp, ms.Temp);
  }

  // ---- 18. C2: реальные профили (фикстура 25 записей) не сломаны миграцией ----

  // Приёмка (d): фикстура повторяет форму реального settings.json (план §1.1):
  // Global = TotalPool / PerSlot 1024 / Slots 1; 25 профилей, из них большинство —
  // TotalPool с унаследованным PerSlot=1024, пара — PerSlotLimit / ModelDefault с явными
  // значениями. Уже мигрированный файл (5.1): повторный прогон миграции ничего не ломает
  // и не перезаписывает явные значения.
  [Fact]
  public void RealProfiles_Fixture_TwentyFive_Not_Broken_By_Migration() // приёмка (d)
  {
    var perModel = new Dictionary<string, ModelSettings>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < 23; i++)
      // Большинство профилей — общий пул, унаследованный PerSlot=1024 (как в реальном файле).
      perModel[$"W:\\Models\\model-{i:D2}.gguf"] =
        new ModelSettings { Mode = ContextMode.TotalPool, PerSlotContextLimit = 1024, Context = 262144 };
    // Два профиля с явными настройками (реальные gpt-oss-20b / DeepSeek-V4-Flash из §1.1).
    perModel["W:\\Models\\gpt-oss-20b-F16.gguf"] =
      new ModelSettings { Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 64944, Context = 131072 };
    perModel["W:\\Models\\deepseek-v4-flash.gguf"] =
      new ModelSettings { Mode = ContextMode.ModelDefault, PerSlotContextLimit = 64944, Context = 262144 };

    var s = new AppSettings { SettingsVersion = "5.1", Global = new GlobalParams(), PerModel = perModel };
    Assert.Equal(25, s.PerModel.Count);

    // Уже мигрированный файл: двойной прогон миграции — идемпотентен.
    SettingsMigrations.MigratePerModel(s);
    SettingsMigrations.MigratePerModel(s);

    Assert.Equal("5.1", s.SettingsVersion);

    // Явные профили сохранены как есть (не перезаписаны Global).
    var gpt = s.PerModel["W:\\Models\\gpt-oss-20b-F16.gguf"];
    Assert.Equal(ContextMode.PerSlotLimit, gpt.Mode);
    Assert.Equal(64944, gpt.PerSlotContextLimit);
    var ds = s.PerModel["W:\\Models\\deepseek-v4-flash.gguf"];
    Assert.Equal(ContextMode.ModelDefault, ds.Mode);
    Assert.Equal(64944, ds.PerSlotContextLimit);

    // Остальные 23 — остались TotalPool с PerSlot=1024.
    Assert.All(
      s.PerModel.Values.Where(m => m.Context == 262144 && m.PerSlotContextLimit == 1024),
      m => Assert.Equal(ContextMode.TotalPool, m.Mode));
  }
}
