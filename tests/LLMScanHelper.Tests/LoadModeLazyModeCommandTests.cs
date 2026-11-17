using System.IO;
using System.Reflection;

using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.ViewModels;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Эмиссия флагов загрузки модели (--load-mode / --lazy-mode, D1). Флаги по-модельные
/// (Q4): значение в LlamaServerParams, строка собирается билдером из GgufInfo в памяти
/// (без парсинга файла).
/// </summary>
public class LoadModeLazyModeCommandTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
  };

  [Theory]
  [InlineData("--load-mode auto")]
  [InlineData("--load-mode none")]
  [InlineData("--load-mode mmap")]
  [InlineData("--load-mode mlock")]
  [InlineData("--load-mode mmap+mlock")]
  [InlineData("--load-mode dio")]
  public void Emits_LoadMode_ForEachValue(string value)
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams { LoadMode = value }, Gguf(), ModelPath);
    Assert.Contains(value, cmd);
  }

  [Theory]
  [InlineData("--lazy-mode on")]
  [InlineData("--lazy-mode auto")]
  [InlineData("--lazy-mode off")]
  public void Emits_LazyMode_ForEachValue(string value)
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams { LazyMode = value }, Gguf(), ModelPath);
    Assert.Contains(value, cmd);
  }

  [Fact]
  public void No_Emision_When_Empty()
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams(), Gguf(), ModelPath);
    Assert.DoesNotContain("--load-mode", cmd);
    Assert.DoesNotContain("--lazy-mode", cmd);
  }

  [Fact]
  public void LoadMode_And_LazyMode_Together()
  {
    string cmd = LlamaServerCommandBuilder.Build(
      new LlamaServerParams { LoadMode = "mmap", LazyMode = "on" }, Gguf(), ModelPath);
    Assert.Contains("--load-mode mmap", cmd);
    Assert.Contains("--lazy-mode on", cmd);
  }

  [Fact]
  public void No_Emision_When_Empty_Does_Not_Change_Baseline()
  {
    // Нейтральный дефолт ("" → не эмитировать): строка с пустыми полями = строка baseline.
    string empty = LlamaServerCommandBuilder.Build(new LlamaServerParams(), Gguf(), ModelPath);
    string withDefaults = LlamaServerCommandBuilder.Build(
      new LlamaServerParams { LoadMode = "", LazyMode = "" }, Gguf(), ModelPath);
    Assert.Equal(empty, withDefaults);
  }

  // ==================== Проводка через VM (замечание ревьюера к D1) ====================

  private const string VmModelPath = @"W:\LLStudio\Models\test\model.gguf";
  private static readonly Type VmType = typeof(MainViewModel);

  private static GgufInfo VmGguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
  };

  /// <summary>
  /// Полный путь через VM (замечание ревьюера к D1): задать LoadMode/LazyMode в VM →
  /// FlushPendingSave → новый SettingsStore на том же файле → Load → ApplyModelProfile →
  /// BuildCommand → строка. Закрывает пробел, где контрол был не привязан: выбор в ComboBox
  /// → VM-свойство → сохранение в профиль → перезагрузка → эмиссия в строке.
  /// </summary>
  private static string VmRoundTrip(string vmProp, string value)
  {
    string tmp = Path.Combine(Path.GetTempPath(), "llmscan_d1_" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
      var vm1 = TestVm.New();
      vm1.UseSettingsStoreForTest(new SettingsStore(tmp));
      VmType.GetProperty(vmProp)!.SetValue(vm1, value);
      vm1._currentPath = VmModelPath;
      vm1._gguf = VmGguf();
      vm1.FlushPendingSave();

      var vm2 = TestVm.New();
      var store2 = new SettingsStore(tmp);
      store2.Load();
      vm2.UseSettingsStoreForTest(store2);
      vm2._gguf = VmGguf();

      var setProfile = VmType.GetMethod(
          "ApplyModelProfile", BindingFlags.NonPublic | BindingFlags.Instance,
          null, new[] { typeof(ModelEntry), typeof(GgufInfo) }, null!);
      setProfile!.Invoke(vm2, new object[] { new ModelEntry { FullPath = VmModelPath, FileName = "model.gguf" }, VmGguf() });

      return vm2.BuildCommand(VmModelPath);
    }
    finally { if (File.Exists(tmp)) File.Delete(tmp); }
  }

  [Theory]
  [InlineData("LoadMode", "mmap", "--load-mode mmap")]
  [InlineData("LoadMode", "dio", "--load-mode dio")]
  [InlineData("LazyMode", "on", "--lazy-mode on")]
  [InlineData("LazyMode", "off", "--lazy-mode off")]
  public void Vm_RoundTrip_EmitsFlag(string vmProp, string value, string expected)
  {
    string cmd = VmRoundTrip(vmProp, value);
    Assert.DoesNotContain("(сначала выбери модель)", cmd);
    Assert.Contains(expected, cmd);
  }

  [Fact]
  public void Vm_RoundTrip_Empty_LoadMode_DoesNot_Emit()
  {
    string cmd = VmRoundTrip("LoadMode", "");
    Assert.DoesNotContain("--load-mode", cmd);
  }
}
