using Avalonia.Controls;
using LlmScanHelper.ViewModels;

namespace LlmScanHelper.Views;

public partial class ReasonBudgetMessagesEditorWindow : Window
{
  // Пустой конструктор нужен загрузчику ресурсов Avalonia (runtime loader): иначе build-задача
  // роняет AVLN3001 — «XAML-resource unreachable via runtime loader, no public constructor».
  // Само окно открывается напрямую (new ReasonBudgetMessagesEditorWindow(vm)), поэтому именно
  // конструктор с parentVm зада DataContext — он вызывается из Platform/AvaloniaUiWindows.cs.
  public ReasonBudgetMessagesEditorWindow()
  {
    InitializeComponent();
  }

  public ReasonBudgetMessagesEditorWindow(MainViewModel parentVm) : this()
  {
    DataContext = new ReasonBudgetMessagesEditorViewModel(parentVm);
  }
}
