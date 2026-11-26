using System.IO;
using System.Reflection;

using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.ViewModels;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Переключение per-model серверных параметров (задача C1, дефект F6).
///
/// Проверяет поведение при смене модели:
///   (a) две модели с разными значениями поля → переключение меняет VM-свойство;
///   (b) модель, где поле не задано (null) → переключение НЕ сбрасывает VM-свойство
///       (оно сохраняет предыдущее значение — «молчаливого» сброса нет);
///   (c) FillModelSettings (SaveNow) пишет текущие VM-значения в профиль модели.
///
/// VM строится в памяти (TestVm.New); реальный GGUF не нужен — профиль задаётся в хранилище,
/// а private ApplyModelProfile(ModelEntry, GgufInfo) вызывается reflection (метод private, а
/// менять VM-файлы из тестового скопа нельзя). Минимальный GGUF достаточно дляApplyModelProfile.
/// </summary>
public class ModelProfileSwitchTests
{
  private static readonly Type VmType = typeof(MainViewModel);

  private const string ModelA = @"W:\LLStudio\Models\test\modelA.gguf";
  private const string ModelB = @"W:\LLStudio\Models\test\modelB.gguf";
  private const string ModelC = @"W:\LLStudio\Models\test\modelC.gguf";

  private static string TempFile() =>
    Path.Combine(Path.GetTempPath(), "llmscan_c1_" + Guid.NewGuid().ToString("N") + ".json");

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
    HasReasoning = false, HasChatTemplate = false, ToolSupport = ToolSupportKind.No,
  };

  private static ModelEntry Entry(string path) => new() { FullPath = path, FileName = Path.GetFileName(path) };

  // Вызов private ApplyModelProfile(ModelEntry, GgufInfo) — повторяет шаг LoadModelAsync.
  private static void ApplyProfile(MainViewModel vm, string path)
  {
    vm._gguf = Gguf();
    vm._currentPath = path;
    var m = VmType.GetMethod(
        "ApplyModelProfile",
        BindingFlags.NonPublic | BindingFlags.Instance, null,
        new[] { typeof(ModelEntry), typeof(GgufInfo) }, null!)
    ?? throw new MissingMethodException("ApplyModelProfile не найден");
    m.Invoke(vm, new object[] { Entry(path), Gguf() });
  }

  // Хранилище на временном файле из заданного AppSettings (seed → Save → новый store → Load).
  private static MainViewModel VmWithStore(AppSettings app)
  {
    string tmp = TempFile();
    try
    {
      new SettingsStore(tmp).Save(app);
      var store = new SettingsStore(tmp);
      store.Load();
      var vm = TestVm.New();
      vm.UseSettingsStoreForTest(store);
      return vm;
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  private static AppSettings StoreWith(params (string path, ModelSettings ms)[] profiles)
  {
    var perModel = new Dictionary<string, ModelSettings>(StringComparer.OrdinalIgnoreCase);
    foreach (var (path, ms) in profiles) perModel[path] = ms;
    return new AppSettings
    {
      SettingsVersion = "5.1",
      Global = new GlobalParams(),
      PerModel = perModel,
    };
  }

  // (a) две модели с разным PerSlot → переключение меняет VM-свойство.
  [Fact]
  public void Switching_Models_Changes_PerSlot()
  {
    var a = new ModelSettings { PerSlotContextLimit = 8192 };
    var b = new ModelSettings { PerSlotContextLimit = 2048 };
    var vm = VmWithStore(StoreWith((ModelA, a), (ModelB, b)));

    ApplyProfile(vm, ModelA);
    Assert.Equal(8192, vm.PerSlotContextLimit);

    ApplyProfile(vm, ModelB);   // переключение
    Assert.Equal(2048, vm.PerSlotContextLimit);   // значение изменилось
  }

  // (b) модель без PerSlot (null) → переключение НЕ сбрасывает VM-свойство.
  [Fact]
  public void Unset_PerSlot_Keeps_Previous_Value()
  {
    var a = new ModelSettings { PerSlotContextLimit = 8192 };
    var c = new ModelSettings();          // PerSlotContextLimit = null (не задано)
    var vm = VmWithStore(StoreWith((ModelA, a), (ModelC, c)));

    ApplyProfile(vm, ModelA);
    Assert.Equal(8192, vm.PerSlotContextLimit);

    ApplyProfile(vm, ModelC);             // переключение на профиль без PerSlot
    Assert.Equal(8192, vm.PerSlotContextLimit);   // сохранено предыдущее, без сброса
  }

  // (c) FillModelSettings (SaveNow) пишет текущие VM-значения в профиль модели.
  [Fact]
  public void FillModelSettings_Writes_Current_Vm_Values()
  {
    var vm = TestVm.New();
    var tmp = TempFile();
    try
    {
      vm.UseSettingsStoreForTest(new SettingsStore(tmp));
      vm._currentPath = ModelA;

      vm.ContextMode = ContextMode.PerSlotLimit;
      vm.PerSlotContextLimit = 5555;
      vm.Batch = 999;
      vm.Slots = 7;
      vm.KvOffload = TriStateFlag.On;

      vm.SaveNow();   // FillModelSettings → профиль модели

      var store = new SettingsStore(tmp);
      store.Load();
      var ms = store.Settings.PerModel[ModelA];

      Assert.Equal(ContextMode.PerSlotLimit, ms.Mode);
      Assert.Equal(5555, ms.PerSlotContextLimit);
      Assert.Equal(999, ms.Batch);
      Assert.Equal(7, ms.Slots);
      Assert.Equal(TriStateFlag.On, ms.KvOffload);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }
}
