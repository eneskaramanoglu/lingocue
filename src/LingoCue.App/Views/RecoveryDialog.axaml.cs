using Avalonia.Controls;
using Avalonia.Interactivity;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

/// <summary>Offers unsaved work after a crash. Its result is the copy to open, or null.</summary>
public partial class RecoveryDialog : Window
{
    public RecoveryDialog()
    {
        InitializeComponent();
    }

    public RecoveryDialog(RecoveryViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        viewModel.Emptied += (_, _) => Close(null);
    }

    private void OnLater(object? sender, RoutedEventArgs e) => Close(null);

    private void OnRecover(object? sender, RoutedEventArgs e) => Close((DataContext as RecoveryViewModel)?.Selected?.Copy);
}
