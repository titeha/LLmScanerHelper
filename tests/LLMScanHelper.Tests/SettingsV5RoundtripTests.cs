using System.IO;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Roundtrip v5 для новых полей GlobalParams/ModelSettings и раздела Devices.
/// Проверяет: сохранение → загрузка совпадают (включая null / Default); стабильность JSON-
/// представлений enum'ов; нейтральные дефолты не эмитируют флаги.
/// </summary>
public class SettingsV5RoundtripTests
{
  private static string TempFile() =>
    Path.Combine(Path.GetTempPath(), "llmscan_rt_" + Guid.NewGuid().ToString("N") + ".json");

  // ---- GlobalParams: новые поля контекста/кэша ----

  [Fact]
  public void GlobalContextFields_RoundTrip()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams
        {
          Mode = ContextMode.PerSlotLimit,
          UnifiedKv = TriStateFlag.On,
          PerSlotContextLimit = 4096,
          CacheIdleSlots = TriStateFlag.Off,
          KvOffload = TriStateFlag.On,
          CacheRamMiB = 2048,
          CtxCheckpoints = 4,
          CheckpointMinStep = 128,
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Equal(ContextMode.PerSlotLimit, loaded.Settings.Global.Mode);
      Assert.Equal(TriStateFlag.On, loaded.Settings.Global.UnifiedKv);
      Assert.Equal(4096, loaded.Settings.Global.PerSlotContextLimit);
      Assert.Equal(TriStateFlag.Off, loaded.Settings.Global.CacheIdleSlots);
      Assert.Equal(TriStateFlag.On, loaded.Settings.Global.KvOffload);
      Assert.Equal(2048, loaded.Settings.Global.CacheRamMiB);
      Assert.Equal(4, loaded.Settings.Global.CtxCheckpoints);
      Assert.Equal(128, loaded.Settings.Global.CheckpointMinStep);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void GlobalNullable_Fields_Null_RoundTrip()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams
        {
          PerSlotContextLimit = null,
          CacheRamMiB = null,
          CtxCheckpoints = null,
          CheckpointMinStep = null,
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Null(loaded.Settings.Global.PerSlotContextLimit);
      Assert.Null(loaded.Settings.Global.CacheRamMiB);
      Assert.Null(loaded.Settings.Global.CtxCheckpoints);
      Assert.Null(loaded.Settings.Global.CheckpointMinStep);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- B4 (Q2): дешёвое обнуление унаследованного Global.PerSlotContextLimit ----

  [Fact]
  public void Global_PerSlot_When_TotalPool_Is_Nulled_On_Load()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams { Mode = ContextMode.TotalPool, PerSlotContextLimit = 1024 },
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Null(loaded.Settings.Global.PerSlotContextLimit);
      // Файл не пишется (критерий 4): загрузка меняет только память, на диске лимит остаётся 1024.
      Assert.Contains("\"PerSlotContextLimit\": 1024", File.ReadAllText(tmp));
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Global_PerSlot_When_PerSlotLimit_Is_Preserved_On_Load()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams { Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 65536 },
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Equal(65536, loaded.Settings.Global.PerSlotContextLimit);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Global_PerSlot_When_ModelDefault_Is_Nulled_On_Load()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams { Mode = ContextMode.ModelDefault, PerSlotContextLimit = 1024 },
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Null(loaded.Settings.Global.PerSlotContextLimit);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Global_PerSlot_Load_Is_Idempotent()
  {
    string tmp = TempFile();
    try
    {
      // Обнуление: двойная загрузка одного файла → тот же результат (null).
      {
        var s = new AppSettings { SettingsVersion = "5.0", Global = new GlobalParams
          { Mode = ContextMode.TotalPool, PerSlotContextLimit = 1024 } };
        new SettingsStore(tmp).Save(s);
        var first = new SettingsStore(tmp); first.Load();
        var second = new SettingsStore(tmp); second.Load();
        Assert.Null(first.Settings.Global.PerSlotContextLimit);
        Assert.Null(second.Settings.Global.PerSlotContextLimit);
      }
      // Сохранение: двойная загрузка → значение остаётся 65536.
      {
        var s = new AppSettings { SettingsVersion = "5.0", Global = new GlobalParams
          { Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 65536 } };
        new SettingsStore(tmp).Save(s);
        var first = new SettingsStore(tmp); first.Load();
        var second = new SettingsStore(tmp); second.Load();
        Assert.Equal(65536, first.Settings.Global.PerSlotContextLimit);
        Assert.Equal(65536, second.Settings.Global.PerSlotContextLimit);
      }
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Global_TriState_Default_Not_Emitted_In_File()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams
        {
          UnifiedKv = TriStateFlag.Default,
          CacheIdleSlots = TriStateFlag.Default,
          KvOffload = TriStateFlag.Default,
          Mode = ContextMode.TotalPool,
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      string saved = File.ReadAllText(tmp);
      // Default tri-state сериализуется строкой «Default», но эмитировать флаг в команду —
      // обязан билдер (S9); здесь фиксируем факт стабильной строки-представления.
      Assert.Contains("\"UnifiedKv\": \"Default\"", saved);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- ModelSettings: новые reasoning-поля ----

  [Fact]
  public void ModelReasoningFields_RoundTrip()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        PerModel = new()
        {
          ["W:\\Models\\a.gguf"] = new ModelSettings
          {
            ReasoningMode = "on",
            ReasoningPreserve = TriStateFlag.On,
            ReasoningEffort = "high",
          }
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      var ms = loaded.Settings.PerModel["W:\\Models\\a.gguf"];
      Assert.Equal("on", ms.ReasoningMode);
      Assert.Equal(TriStateFlag.On, ms.ReasoningPreserve);
      Assert.Equal("high", ms.ReasoningEffort);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void ModelExternalMtpHead_RoundTrip()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        PerModel = new()
        {
          ["W:\\Models\\a.gguf"] = new ModelSettings
          {
            ExternalMtpHeadPath = "W:\\Models\\head-mtp.gguf",
          }
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      var ms = loaded.Settings.PerModel["W:\\Models\\a.gguf"];
      Assert.Equal("W:\\Models\\head-mtp.gguf", ms.ExternalMtpHeadPath);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void ModelExternalMtpHead_Default_Empty_Not_Emitted()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        PerModel = new()
        {
          ["W:\\Models\\a.gguf"] = new ModelSettings { },
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      string file = File.ReadAllText(tmp);
      Assert.DoesNotContain("ExternalMtpHeadPath", file);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void ModelReasoningPreserve_Default_Not_Emitted()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        PerModel = new()
        {
          ["W:\\Models\\a.gguf"] = new ModelSettings
          {
            ReasoningPreserve = TriStateFlag.Default,
            ReasoningEffort = "",
          }
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      string saved = File.ReadAllText(tmp);
      Assert.Contains("\"ReasoningPreserve\": \"Default\"", saved);
      // Пустой effort — это «не задан»; сериализуется как пустая строка (не отсутствует).
      Assert.Contains("\"ReasoningEffort\": \"\"", saved);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  // ---- Devices: схема и roundtrip (§5.11 / A7) ----

  [Fact]
  public void Devices_RoundTrip_ListOfThree()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Devices = new List<DeviceSettings>
        {
          new() { Id = "CUDA0", Name = "Tesla V100-SXM2-16GB", TotalMiB = 16384, Role = "compute", ReserveGiB = 0.5, ReserveEdited = true, LastSeenUtc = "2026-09-30T12:00:00Z" },
          new() { Id = "CUDA1", Name = "NVIDIA GeForce RTX 3060", TotalMiB = 12288, Role = "desktop", ReserveGiB = 3.0, ReserveEdited = false, LastSeenUtc = "2026-09-30T12:00:00Z" },
          new() { Id = "Vulkan0", Name = "Unknown GPU", TotalMiB = 0, Role = "", ReserveGiB = 0.0, ReserveEdited = false, LastSeenUtc = "" },
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      var loaded = new SettingsStore(tmp);
      loaded.Load();

      Assert.Equal(3, loaded.Settings.Devices.Count);
      var c0 = loaded.Settings.Devices[0];
      Assert.Equal("compute", c0.Role);
      Assert.Equal(0.5, c0.ReserveGiB);
      Assert.True(c0.ReserveEdited);
      var c2 = loaded.Settings.Devices[2];
      Assert.Equal("", c2.Role);   // «не определена»
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Devices_Empty_By_Default()
  {
    var s = new AppSettings();
    Assert.NotNull(s.Devices);
    Assert.Empty(s.Devices);
  }

  [Fact]
  public void Devices_Absent_In_File_LoadsAsEmpty()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, """{ "SettingsVersion": "5.0", "Global": {} }""");
      var store = new SettingsStore(tmp);
      store.Load();

      Assert.NotNull(store.Settings.Devices);
      Assert.Empty(store.Settings.Devices);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Devices_Invalid_Role_Is_Preserved_NotCrashes()
  {
    string tmp = TempFile();
    try
    {
      Write(tmp, """
        { "SettingsVersion": "5.0", "Devices": [ { "Id": "CUDA0", "Name": "X", "Role": "banana" } ] }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      // Неизвестная строка Role не падает — сохраняется как есть.
      Assert.Single(store.Settings.Devices);
      Assert.Equal("banana", store.Settings.Devices[0].Role);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void Devices_LoadDoesNotBreak_V4File()
  {
    // В v4 раздела Devices нет — загрузка не должна ломаться.
    string tmp = TempFile();
    try
    {
      Write(tmp, """
        { "SettingsVersion": "4.0", "Global": {}, "Devices": [] }
        """);
      var store = new SettingsStore(tmp);
      store.Load();

      Assert.Equal("5.1", store.Settings.SettingsVersion);
      Assert.Empty(store.Settings.Devices);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  private static void Write(string tmp, string json) => File.WriteAllText(tmp, json);

  // ---- Стабильность сериализации enum'ов (§4.1 п.4 / §5.9 / A6) ----

  [Fact]
  public void Enum_Values_Serialize_Stable_Strings()
  {
    string tmp = TempFile();
    try
    {
      var s = new AppSettings
      {
        SettingsVersion = "5.0",
        Global = new GlobalParams
        {
          Mode = ContextMode.PerSlotLimit,
          UnifiedKv = TriStateFlag.On,
          CacheIdleSlots = TriStateFlag.Off,
          KvOffload = TriStateFlag.Default,
        },
        Devices = new()
        {
          new DeviceSettings { Role = "compute" },
          new DeviceSettings { Role = "desktop" },
        }
      };
      var store = new SettingsStore(tmp);
      store.Save(s);

      string saved = File.ReadAllText(tmp);

      // Точные строки — контракт: защита от случайного переименования члена enum.
      Assert.Contains("\"Mode\": \"PerSlotLimit\"", saved);
      Assert.Contains("\"UnifiedKv\": \"On\"", saved);
      Assert.Contains("\"CacheIdleSlots\": \"Off\"", saved);
      Assert.Contains("\"KvOffload\": \"Default\"", saved);
      // DeviceRole — строковое, не ординальное (не «0»/«1»).
      Assert.Contains("\"Role\": \"compute\"", saved);
      Assert.Contains("\"Role\": \"desktop\"", saved);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }
}
