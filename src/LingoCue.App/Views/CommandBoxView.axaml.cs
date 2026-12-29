using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

public partial class CommandBoxView : UserControl
{
    private IInputElement? _focusBefore;

    public CommandBoxView()
    {
        InitializeComponent();
        Backdrop.PointerPressed += (_, e) =>
        {
            ViewModel?.CloseCommand.Execute(null);
            e.Handled = true;
        };

        // A click runs the row; tunnel, so the list does not take the focus from the text box first.
        RowList.AddHandler(PointerReleasedEvent, OnRowReleased, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDownFirst, RoutingStrategies.Tunnel);
    }

    private CommandBoxViewModel? ViewModel => DataContext as CommandBoxViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        if (IsVisible)
        {
            _focusBefore = window.FocusManager?.GetFocusedElement();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => QueryBox.Focus());
        }
        else
        {
            // Back to where the user was; an entry that opens a setting moves the focus on afterwards.
            _focusBefore?.Focus();
            _focusBefore = null;
        }
    }

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: CommandBoxRow row })
        {
            ViewModel?.Run(row);
            e.Handled = true;
        }
    }

    private void OnKeyDownFirst(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } box)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                box.MoveSelection(1);
                break;
            case Key.Up:
                box.MoveSelection(-1);
                break;
            case Key.Enter:
                box.Run(box.SelectedRow);
                break;
            case Key.Escape:
                box.CloseCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
