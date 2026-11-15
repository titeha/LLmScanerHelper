using System.Collections.ObjectModel;
using LlmScanHelper.ViewModels;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// A1: редактор сообщений reason-budget — VM (commit / close / режимы).
/// Тесты вызывают публичные команды VM (SaveCommand / CancelCommand / DeleteCommand),
/// а не приватные методы — иначе это тест «на тест».
/// </summary>
public class ReasonBudgetEditorTests
{
  private static (MainViewModel Parent, ReasonBudgetMessagesEditorViewModel Vm) NewVm(IEnumerable<string> seed)
  {
    var parent = TestVm.New();
    var vm = new ReasonBudgetMessagesEditorViewModel(parent);
    // Сидим рабочую копию VM. _originalList читается только в конструкторе и
    // дальше не используется, поэтому замена Messages эквивалентна сид-списку родителя.
    vm.Messages.Clear();
    foreach (var m in seed) vm.Messages.Add(m);
    return (parent, vm);
  }

  /// <summary>(a) edit: SaveCommand должен закоммитить отредактированный текст в родителя.</summary>
  [Fact]
  public void Edit_SaveCommand_PersistsEditedText()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });

    vm.SelectedMessage = "msg one";
    vm.EditText = "msg one EDITED";

    vm.SaveCommand.Execute(null);

    Assert.Equal("msg one EDITED", parent.ReasonBudgetMessages[0]);
  }

  /// <summary>(b) edit: CancelCommand не меняет родительский список и поднимает запрос закрытия.</summary>
  [Fact]
  public void Edit_CancelCommand_DoesNotChangeData_AndRaisesClose()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });

    vm.SelectedMessage = "msg one";
    vm.EditText = "msg one EDITED";

    var closed = false;
    vm.CloseRequested += (_, _) => closed = true;

    vm.CancelCommand.Execute(null);

    Assert.True(closed, "CancelCommand должен поднять запрос закрытия окна");
    Assert.Single(parent.ReasonBudgetMessages);
    Assert.Equal("msg one", parent.ReasonBudgetMessages[0]);
  }

  /// <summary>(c) add: SaveCommand добавляет новое сообщение из поля ввода.</summary>
  [Fact]
  public void Add_SaveCommand_AddsNewMessage()
  {
    var (parent, vm) = NewVm(new[] { "msg one" });

    Assert.Null(vm.SelectedMessage);
    vm.EditText = "msg two";

    vm.SaveCommand.Execute(null);

    Assert.Contains("msg two", parent.ReasonBudgetMessages);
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
