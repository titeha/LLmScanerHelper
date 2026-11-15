using System.Windows;
using LlmScanHelper.ViewModels;
using MvvmUtilites;

namespace LlmScanHelper.Views;

/// <summary>
/// Логика взаимодействия для ReasonBudgetMessagesEditorWindow.xaml
/// </summary>
public partial class ReasonBudgetMessagesEditorWindow : Window
{
  public ReasonBudgetMessagesEditorWindow(MainViewModel parentVm)
  {
    InitializeComponent();
    DataContext = new ReasonBudgetMessagesEditorViewModel(parentVm);
    var vm = DataContext as ReasonBudgetMessagesEditorViewModel;
    // A2: запрос на закрытие (поднимает CancelCommand) → фактическое закрытие окна.
    vm?.CloseRequested += (_, _) => this.Close();
  }
}
