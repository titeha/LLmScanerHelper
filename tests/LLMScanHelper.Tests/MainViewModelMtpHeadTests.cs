using LlmScanHelper.ViewModels;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Внешняя MTP-голова на уровне VM (шаг 4): способность «есть голова», авто-включение спекуляции
/// при выборе головы, передача пути в ToParams, производные флаги видимости. VM строится в памяти
/// (TestVm.New), реальный GGUF/файлы не нужны.
/// </summary>
public class MainViewModelMtpHeadTests
{
  [Fact]
  public void Default_No_ExternalMtpHead()
  {
    var vm = TestVm.New();

    Assert.False(vm.HasExternalMtpHead);
    Assert.Empty(vm.ExternalMtpHeadCandidates);
    Assert.False(vm.IsExternalMtpHeadSelected);
    // Нет встроенной MTP и нет головы — секция скрыта.
    Assert.False(vm.IsMtpSectionVisible);
  }

  [Fact]
  public void ExternalMtpHeadPath_Set_AutoEnables_Speculation()
  {
    var vm = TestVm.New();

    vm.ExternalMtpHeadPath = "W:\\Models\\head-mtp.gguf";

    Assert.True(vm.IsExternalMtpHeadSelected);
    Assert.Equal("W:\\Models\\head-mtp.gguf", vm.ExternalMtpHeadPath);
    // Выбор головы автоматически включает спекуляцию (требование билдера: draft-simple).
    Assert.True(vm.MtpChecked);
    Assert.True(vm.IsMtpControlsEnabled);
  }

  [Fact]
  public void ExternalMtpHeadPath_Clear_IsDeselected()
  {
    var vm = TestVm.New();
    vm.ExternalMtpHeadPath = "W:\\Models\\head-mtp.gguf";
    Assert.True(vm.IsExternalMtpHeadSelected);

    vm.ExternalMtpHeadPath = null;

    Assert.False(vm.IsExternalMtpHeadSelected);
    // Головы нет, встроенной MTP нет → поля draft не активны.
    Assert.False(vm.IsMtpControlsEnabled);
  }

  [Fact]
  public void ToParams_Carries_SelectedExternalMtpHead()
  {
    var vm = TestVm.New();
    vm.ExternalMtpHeadPath = "W:\\Models\\head-mtp.gguf";

    var p = vm.ToParams();

    // F3: в params — выбранная голова (путь + тип). Без загруженной модели кандидатов нет →
    // путь сохранён, тип Unknown (валидатор даст ExternalMtpHeadTypeUnknown, билдер не эмитит).
    Assert.NotNull(p.SelectedExternalMtpHead);
    Assert.Equal("W:\\Models\\head-mtp.gguf", p.SelectedExternalMtpHead!.Path);
  }
}
