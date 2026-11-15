using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using LlmScanHelper.Models.Settings;
using LlmScanHelper.ViewModels;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// A1: редактор сообщений reason-budget — VM (commit / close / режимы).
/// Тесты вызывают публичные команды VM (SaveCommand / CancelCommand / DeleteCommand),
/// а не приватные методы — иначе это тест «на тест».
///
/// Изоляция (важно для соседних тестов):
/// - ReasonBudgetMessages родителя инициализируется из глобального settings.json в
///   конструкторе MainViewModel (через _store.Load()), поэтому сидить родителя нельзя;
///   сидится рабочая копия VM (публичное Messages), а SaveCommand перезаписывает
///   родителя этой копией.
/// - SaveCommand -> SaveNow -> _store.Save() иначе писало бы в shared settings.json
///   директории сборки и ломало другие тесты (см. RegressionReasonBudgetMessages).
///   Поэтому через internal-хук UseSettingsStoreForTest подставляется SettingsStore с
///   temp-файлом: персист идёт в изолированный файл, а в-память parent остаётся
///   источником истины для ассерций. Хук доступен тестам (см. ViewmodelWiringTests).
/// </summary>
public class ReasonBudgetEditorTests
{
  private static (MainViewModel Parent, ReasonBudgetMessagesEditorViewModel Vm) NewVm(IEnumerable<string> seed)
  {
    var parent = TestVm.New();
    var vm = new ReasonBudgetMessagesEditorViewModel(parent);

    // Изолируем персист: _store -> SettingsStore(temp-файл) через internal-хук.
    var tempPath = Path.Combine(Path.GetTempPath(), "rtb_" + Guid.NewGuid().ToString("N") + ".json");
    parent.UseSettingsStoreForTest(new SettingsStore(tempPath));

    // Сидим рабочую копию VM (публичное Messages); _originalList дальше не читается.
    vm.Messages.Clear();
    foreach (var m in seed) vm.Messages.Add(m);
    return (parent, vm);
  }

  /// <summary>(a) edit: SaveCommand должен закоммитить отредактированный текст в родителя.</summary>
  [Fact]
  public void Edit_SaveCommand_PersistsEditedText()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });
    var before = parent.ReasonBudgetMessages.ToList();

    vm.SelectedMessage = "msg one";
    vm.EditCommand.Execute(null);  // edit-режим: EditText = SelectedMessage
    vm.EditText = "msg one EDITED";  // пользователь меняет текст
    vm.SaveCommand.Execute(null);

    Assert.Contains("msg one EDITED", parent.ReasonBudgetMessages);
    Assert.DoesNotContain("msg one", parent.ReasonBudgetMessages);
    Assert.NotEqual(before, parent.ReasonBudgetMessages.ToList());
  }

  /// <summary>(b) edit: CancelCommand не меняет родительский список и поднимает запрос закрытия.</summary>
  [Fact]
  public void Edit_CancelCommand_DoesNotChangeData_AndRaisesClose()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });
    var before = parent.ReasonBudgetMessages.ToList();

    vm.SelectedMessage = "msg one";
    vm.EditCommand.Execute(null);  // edit-режим
    vm.EditText = "msg one EDITED";

    var closed = false;
    vm.CloseRequested += (_, _) => closed = true;

    vm.CancelCommand.Execute(null);

    Assert.True(closed, "CancelCommand должен поднять запрос закрытия окна");
    Assert.Equal(before, parent.ReasonBudgetMessages.ToList());
  }

  /// <summary>(c) add: SaveCommand добавляет новое сообщение из поля ввода.</summary>
  [Fact]
  public void Add_SaveCommand_AddsNewMessage()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });
    var before = parent.ReasonBudgetMessages.ToList();

    Assert.Null(vm.SelectedMessage);
    vm.EditText = "msg two";
    vm.SaveCommand.Execute(null);

    Assert.Contains("msg two", parent.ReasonBudgetMessages);
    Assert.NotEqual(before, parent.ReasonBudgetMessages.ToList());
  }

  /// <summary>(d) delete: DeleteCommand удаляет выбранное сообщение из родителя.</summary>
  [Fact]
  public void Delete_DeleteCommand_RemovesMessage()
  {
    var (parent, vm) = NewVm(new[] { "msg one", "msg two" });

    vm.SelectedMessage = "msg one";

    vm.DeleteCommand.Execute(null);

    Assert.DoesNotContain("msg one", parent.ReasonBudgetMessages);
    Assert.Contains("msg two", parent.ReasonBudgetMessages);
  }
}
