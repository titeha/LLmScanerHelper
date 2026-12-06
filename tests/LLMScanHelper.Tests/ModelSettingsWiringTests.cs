using System.IO;
using System.Reflection;

using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.ViewModels;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Проводка по-модельных серверных полей <see cref="ModelSettings"/> (дефект F6).
///
/// Задача C3 НЕ чинит проводку — она создаёт красный тест-каталог, который фиксирует, какие поля
/// не проводятся, и roundtrip-хелпер, которым будет приемляться каждый новый флаг в D-волне.
/// Проводку чинят C1/C2.
///
/// Каждое из 19 полей F6-блока (<c>SettingsStore.cs</c>, строки ~127–163) по контракту F6 обязан
/// читаться в <c>ApplyModelProfile()</c> и писаться в <c>FillModelSettings()</c>. Сейчас оба
/// метода эти поля игнорируют, поэтому тест красный — он проверяет РЕАЛЬНУЮ проводку в обоих
/// направлениях:
///   • WRITE — <c>FillModelSettings</c> перписывает VM-свойство в <c>ModelSettings</c> при SaveNow;
///   • READ  — <c>ApplyModelProfile</c> читает поле из профиля модели в VM-свойство.
///
/// Roundtrip-хелпер делает полный цикл: «задал → SaveNow → новый SettingsStore → Apply →
/// ToParams → строка». VM строится в памяти (TestVm.New), реальный GGUF/файлы не нужны — путь
/// модели задаётся напрямую, как в ViewmodelWiringTests.
/// </summary>
public class ModelSettingsWiringTests
{
  // Путь модели — ключ по-модельного профиля. Файл не нужен: профиль задаётся в хранилище напрямую.
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";
  private static readonly Type VmType = typeof(MainViewModel);

  private static string TempFile() =>
    Path.Combine(Path.GetTempPath(), "llmscan_f6_" + Guid.NewGuid().ToString("N") + ".json");

  // Минимальный валидный GGUF для ApplyModelProfile: все поля имеют разумные дефолты.
  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
    HasReasoning = false, HasChatTemplate = false, ToolSupport = ToolSupportKind.No,
  };

  private static ModelEntry Entry() => new() { FullPath = ModelPath, FileName = "model.gguf" };

  private static PropertyInfo VmProp(string name) =>
    VmType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
    ?? throw new MissingMemberException("VM-свойство не найдено: " + name);

  // Применение профиля модели: повторяет LoadModelAsync — ставит _gguf/_currentPath и вызывает
  // private ApplyModelProfile(ModelEntry, GgufInfo) (reflection, так как метод private, а править
  // VM-файлы (разрешено только чтение) запрещено скопом задачи). _gguf/_currentPath нужны BuildCommand
  // для сборки реальной команды (ToParams → строка), а не плейсхолдера «выбери модель».
  private static void LoadProfile(MainViewModel vm)
  {
    vm._gguf = Gguf();
    vm._currentPath = ModelPath;
    var m = VmType.GetMethod(
        "ApplyModelProfile",
        BindingFlags.NonPublic | BindingFlags.Instance, null,
        new[] { typeof(ModelEntry), typeof(GgufInfo) }, null!)
    ?? throw new MissingMethodException("ApplyModelProfile не найден");
    m.Invoke(vm, new object[] { Entry(), Gguf() });
  }

  /// <summary>
  /// Roundtrip-хелпер (полный цикл из acceptance): «задал → SaveNow → новый SettingsStore →
  /// Apply → ToParams → строка». Ставит значение в VM-свойство, сохраняет (SaveNow), открывает
  /// новый SettingsStore на том же файле, грузит, применяет профиль (ApplyModelProfile), собирает
  /// команду (ToParams → BuildCommand). Возвращает командную строку и значение VM-свойства после
  /// применения профиля.
  /// </summary>
  private static (string Command, object? VmValue) RoundTrip(string msField, string vmProp, object value)
  {
    string tmp = TempFile();
    try
    {
      // «задал»: значение в VM-свойство текущей модели.
      var vm1 = TestVm.New();
      vm1.UseSettingsStoreForTest(new SettingsStore(tmp));
      VmProp(vmProp).SetValue(vm1, value);

      // SaveNow: синхронное сохранение профиля модели (путь модели — ключ профиля).
      vm1._currentPath = ModelPath;
      vm1.FlushPendingSave();

      // « новый SettingsStore на том же файле» → загрузка.
      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load();
      vm2.UseSettingsStoreForTest(store2);

      // Apply: применить загруженный профиль модели к VM.
      LoadProfile(vm2);

      // ToParams → строка команды.
      string command = vm2.BuildCommand(ModelPath);
      object? vmValue = VmProp(vmProp).GetValue(vm2);
      return (command, vmValue);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  /// <summary>
  /// Пол цикла в обратную сторону: задать значение прямо в <c>ModelSettings</c> → загрузка →
  /// Apply (ApplyModelProfile) → VM-свойство. Проверяет, что модельный профиль читается в VM
  /// независимо от записи. Для непроведённых полей ApplyModelProfile значение игнорирует.
  /// </summary>
  private static object? ApplyFromStore(string msField, string vmProp, object value)
  {
    string tmp = TempFile();
    try
    {
      var app = new AppSettings
      {
        SettingsVersion = "5.1",
        Global = new GlobalParams(),
        PerModel = new Dictionary<string, ModelSettings>(StringComparer.OrdinalIgnoreCase)
        {
          [ModelPath] = new ModelSettings(),
        },
      };
      // Задаём значение прямо в поле ModelSettings (reflection). Неофолтное → миграция не перетрёт.
      typeof(ModelSettings).GetProperty(msField)!.SetValue(app.PerModel[ModelPath], value);

      // Сохранить засеянный профиль в файл, затем открыть новый store на том же файле (иначе
      // засей теряется — Load читал бы пустой файл). Это и есть «read из профиля модели».
      new SettingsStore(tmp).Save(app);
      var loaded = new SettingsStore(tmp);
      loaded.Load();

      var vm = TestVm.New();
      vm.UseSettingsStoreForTest(loaded);
      LoadProfile(vm);
      return VmProp(vmProp).GetValue(vm);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  /// <summary>
  /// Каталог полей: ModelSettings-поле → VM-свойство → неофолтное тестовое значение.
  /// Все 19 полей F6-блока, которые по контракту F6 обязаны проводиться в обоих направлениях.
  /// </summary>
  public static IEnumerable<object[]> WiredFields() => new[]
  {
    // Режим задания контекста / unified KV / перслотный лимит / кэш.
    new object[] { "Mode", "ContextMode", ContextMode.PerSlotLimit },
    new object[] { "PerSlotContextLimit", "PerSlotContextLimit", 12345 },
    new object[] { "KvOffload", "KvOffload", TriStateFlag.On },
    new object[] { "CacheRamMiB", "CacheRam", 4321 },
    new object[] { "CacheIdleSlots", "CacheIdleSlots", TriStateFlag.On },
    // Загрузка модели (D1, по-модельно, Q4).
    new object[] { "LoadMode", "LoadMode", "mmap" },
    new object[] { "LazyMode", "LazyMode", "on" },
    // Нагрузка под модель.
    new object[] { "Batch", "Batch", 1234 },
    new object[] { "UBatch", "UBatch", 5678 },
    new object[] { "Slots", "Slots", 9 },
    new object[] { "Threads", "Threads", 13 },
    // Sampling (параметры разработчика).
    new object[] { "SamplingEnabled", "SamplingEnabled", true },
    new object[] { "Temp", "Temp", 0.123 },
    new object[] { "TopK", "TopK", 137 },
    new object[] { "TopP", "TopP", 0.456 },
    new object[] { "MinP", "MinP", 0.789 },
    new object[] { "RepeatPenalty", "RepeatPenalty", 1.5 },
    new object[] { "RepeatLastN", "RepeatLastN", 246 },
    new object[] { "PresencePenalty", "PresencePenalty", 0.5 },
    new object[] { "FrequencyPenalty", "FrequencyPenalty", -0.5 },
    new object[] { "Seed", "Seed", 98765 },
    // Внешняя MTP-голова (F3): путь выбираемой головы — по-модельно (персистит, §13.2).
    new object[] { "ExternalMtpHeadPath", "ExternalMtpHeadPath", @"G:\Models\test\head-mtp.gguf" },
  };

  [Theory]
  [MemberData(nameof(WiredFields))]
  public void ModelSettings_Fields_AreWired(string msField, string vmProp, object value)
  {
    // WRITE + полный roundtrip: FillModelSettings должен перписать VM-свойство в ModelSettings,
    // затем ApplyModelProfile — прочитать обратно. Хелпер сделал полный цикл и собрал команду.
    var (command, vmValue) = RoundTrip(msField, vmProp, value);
    Assert.DoesNotContain("(сначала выбери модель)", command);

    // Значение должно дойти кругом (и при записи, и при чтении из профиля модели).
    // Для непроведённых полей — падает: тест красный.
    Assert.Equal(value, vmValue);

    // READ отдельно: ApplyModelProfile должно читать поле из профиля модели в VM-свойство.
    Assert.Equal(value, ApplyFromStore(msField, vmProp, value));
  }

  // ==================== D2: --op-offload / --no-op-offload (roundtrip, C3-хелпер) ====================

  [Fact]
  public void OpOffload_Off_RoundTrip_EmitsNoOpOffload()
  {  // Off → SaveNow → новый store → Apply → ToParams → строка.
    var (command, _) = RoundTrip("OpOffload", "OpOffload", TriStateFlag.Off);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--no-op-offload", command);
    Assert.DoesNotContain("--op-offload", command);
  }

  [Fact]
  public void OpOffload_On_RoundTrip_EmitsOpOffload()
  {
    var (command, _) = RoundTrip("OpOffload", "OpOffload", TriStateFlag.On);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--op-offload", command);
    Assert.DoesNotContain("--no-op-offload", command);
  }

  [Fact]
  public void OpOffload_Default_RoundTrip_Not_Emitted()
  {
    var (command, _) = RoundTrip("OpOffload", "OpOffload", TriStateFlag.Default);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.DoesNotContain("--op-offload", command);
    Assert.DoesNotContain("--no-op-offload", command);
  }

  // ==================== D3: --moe-cache-mib / --cpu-moe / --n-cpu-moe (roundtrip) ================

  [Fact]
  public void MoeCacheMiB_Combined_CpuMoe_RoundTrip_EmitsBoth()
  {
    // D3 (acceptance п.5): MoeCacheMiB=4096 + CpuMoe=true → SaveNow → новый store → Apply →
    // ToParams → строка содержит оба флага.
    string tmp = TempFile();
    try
    {
      var vm1 = TestVm.New();
      vm1.UseSettingsStoreForTest(new SettingsStore(tmp));
      VmProp("MoeCacheMiB").SetValue(vm1, 4096);
      VmProp("CpuMoe").SetValue(vm1, true);
      vm1._currentPath = ModelPath;
      vm1.FlushPendingSave();

      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load();
      vm2.UseSettingsStoreForTest(store2);
      LoadProfile(vm2);
      string command = vm2.BuildCommand(ModelPath);

      Assert.DoesNotContain("(сначала выбери модель)", command);
      Assert.Contains("--moe-cache-mib 4096", command);
      Assert.Contains("--cpu-moe", command);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void MoeCacheMiB_RoundTrip_EmitsMiBOnly()
  {
    // MoeCacheMiB=2048 (отдельно) → --moe-cache-mib 2048; --cpu-moe / --n-cpu-moe НЕ эмитируются.
    var (command, _) = RoundTrip("MoeCacheMiB", "MoeCacheMiB", 2048);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--moe-cache-mib 2048", command);
    Assert.DoesNotContain("--cpu-moe", command);
    Assert.DoesNotContain("--n-cpu-moe", command);
  }

  [Fact]
  public void CpuMoe_RoundTrip_EmitsCpuMoeOnly()
  {
    // CpuMoe=true (отдельно) → --cpu-moe; --moe-cache-mib / --n-cpu-moe НЕ эмитируются.
    var (command, _) = RoundTrip("CpuMoe", "CpuMoe", true);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--cpu-moe", command);
    Assert.DoesNotContain("--moe-cache-mib", command);
    Assert.DoesNotContain("--n-cpu-moe", command);
  }

  // ==================== D4: --rope-scaling / --rope-scale / --yarn-orig-ctx (roundtrip) ==========

  [Fact]
  public void YaRN_FullSet_RoundTrip_EmitsYarnScaleOrigCtx()
  {
    // D4 (acceptance п.5): RopeScaling=yarn, RopeScale=2.0, YarnOrigCtx=32768 → SaveNow → новый
    // store → Apply → ToParams → строка содержит все три флага. Значение 2.0 эмитируется как «2».
    string tmp = TempFile();
    try
    {
      var vm1 = TestVm.New();
      vm1.UseSettingsStoreForTest(new SettingsStore(tmp));
      VmProp("RopeScaling").SetValue(vm1, "yarn");
      VmProp("RopeScale").SetValue(vm1, 2.0);
      VmProp("YarnOrigCtx").SetValue(vm1, 32768);
      vm1._currentPath = ModelPath;
      vm1.FlushPendingSave();

      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load();
      vm2.UseSettingsStoreForTest(store2);
      LoadProfile(vm2);
      string command = vm2.BuildCommand(ModelPath);

      Assert.DoesNotContain("(сначала выбери модель)", command);
      Assert.Contains("--rope-scaling yarn", command);
      Assert.Contains("--rope-scale 2", command);
      Assert.Contains("--yarn-orig-ctx 32768", command);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Fact]
  public void RopeScale_RoundTrip_SubstitutesYarnType()
  {
    // Масштаб задан, тип нет → подстановка yarn (acceptance п.2).
    var (command, _) = RoundTrip("RopeScale", "RopeScale", 3.0);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--rope-scaling yarn", command);
    Assert.Contains("--rope-scale 3", command);
  }

  [Fact]
  public void YaRN_AllNeutral_RoundTrip_EmitsNothing()
  {
    // Нейтральные дефолты → в строке нет ни одного YaRN-флага.
    var (command, _) = RoundTrip("YarnOrigCtx", "YarnOrigCtx", 0);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.DoesNotContain("--rope-scaling", command);
    Assert.DoesNotContain("--rope-scale", command);
    Assert.DoesNotContain("--yarn-orig-ctx", command);
  }

  [Fact]
  public void YaRN_Advanced_MinusOne_RoundTrip_NotEmitted()
  {
    // Продвинутые: дефолт UI -1 = «не эмитировать» → в ToParams null → флагов нет.
    var (command, _) = RoundTrip("YarnExtFactor", "YarnExtFactor", -1.0);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.DoesNotContain("--yarn-ext-factor", command);
    Assert.DoesNotContain("--yarn-attn-factor", command);
    Assert.DoesNotContain("--yarn-beta-slow", command);
    Assert.DoesNotContain("--yarn-beta-fast", command);
  }

  [Fact]
  public void YaRN_Advanced_Set_RoundTrip_Emits()
  {
    var (command, _) = RoundTrip("YarnBetaFast", "YarnBetaFast", 20.0);
    Assert.DoesNotContain("(сначала выбери модель)", command);
    Assert.Contains("--yarn-beta-fast 20", command);
  }

  // ==================== F3: внешняя MTP-голова — roundtrip «выбрал → сохранил → перечитал → собрал строку» ===

  // private ApplyModelProfile(ModelEntry, GgufInfo) через reflection (метод приватный; править VM-
  // файлы запрещено скопом задачи). Тот же приём, что и в LoadProfile выше.
  private static void ApplyProfile(MainViewModel vm, ModelEntry entry, GgufInfo g)
  {
    var m = VmType.GetMethod(
        "ApplyModelProfile",
        BindingFlags.NonPublic | BindingFlags.Instance, null,
        new[] { typeof(ModelEntry), typeof(GgufInfo) }, null!)
      ?? throw new MissingMethodException("ApplyModelProfile не найден");
    m.Invoke(vm, new object[] { entry, g });
  }

  // Установить выбранную модель без асинхронной перезагрузки (свойство SelectedModel триггерит
  // LoadModelAsync — чтение файла). Поле _selectedModel — private, доступ через reflection.
  private static void SetSelectedModel(MainViewModel vm, ModelEntry entry)
  {
    var f = VmType.GetField("_selectedModel", BindingFlags.NonPublic | BindingFlags.Instance)
      ?? throw new MissingMemberException("_selectedModel не найдено");
    f.SetValue(vm, entry);
  }

  [Fact]
  public void ExternalMtpHeadPath_RoundTrip_EmitsSelectedHead()
  {
    // F3 (acceptance п.1 / §13.2): выбрал ВТОРУЮ голову → SaveNow → новый store → Apply → ToParams
    // → в строке путь именно выбранной головы, тип — из её заголовка (draft-mtp + KV). Модель с
    // built-in MTP, чтобы гейт MtpChecked пережил перезагрузку (ApplyModelProfile ставит
    // MtpChecked = MtpAvailable && ms.MtpChecked).
    string tmp = TempFile();
    const string headPath = @"G:\Models\test\mtp-head-B.gguf";
    var entryWithHead = new ModelEntry
    {
      FullPath = ModelPath,
      FileName = "model.gguf",
      ExternalMtpHeads = new() { new ExternalMtpHead { Path = headPath, Kind = ExternalMtpHeadKind.Mtp } },
    };
    var g = new GgufInfo
    {
      Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
      MtpSize = 1, HasReasoning = false, HasChatTemplate = false, ToolSupport = ToolSupportKind.No,
    };
    try
    {
      var vm1 = TestVm.New();
      vm1.UseSettingsStoreForTest(new SettingsStore(tmp));
      ApplyProfile(vm1, entryWithHead, g);
      vm1.ExternalMtpHeadPath = headPath;   // выбор ⇒ MtpChecked = true
      vm1._currentPath = ModelPath;
      vm1.FlushPendingSave();

      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load();
      vm2.UseSettingsStoreForTest(store2);
      vm2._gguf = g;         // как в LoadProfile: метаданные + путь модели для сборки команды
      vm2._currentPath = ModelPath;
      SetSelectedModel(vm2, entryWithHead);  // ToParams разрешает выбранную голову из SelectedModel
      ApplyProfile(vm2, entryWithHead, g);
      string command = vm2.BuildCommand(ModelPath);

      Assert.DoesNotContain("(сначала выбери модель)", command);
      Assert.Contains("--spec-type draft-mtp", command);
      Assert.Contains("--spec-draft-model \"" + headPath + "\"", command);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }
}
