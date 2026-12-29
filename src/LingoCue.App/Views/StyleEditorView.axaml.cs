using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

public partial class StyleEditorView : UserControl
{
    private StyleEditorViewModel? _viewModel;

    public StyleEditorView()
    {
        InitializeComponent();

        // Dragging any slider or number in the panel is one edit (and one undo step) for the view model.
        AddHandler(NumberSlider.GestureStartedEvent, (_, _) => (DataContext as StyleEditorViewModel)?.BeginGesture());
        AddHandler(NumberSlider.GestureCompletedEvent, (_, _) => (DataContext as StyleEditorViewModel)?.EndGesture());
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.RevealRequested -= OnRevealRequested;
        }

        _viewModel = DataContext as StyleEditorViewModel;
        if (_viewModel is not null)
        {
            _viewModel.RevealRequested += OnRevealRequested;
        }
    }

    // After the tab has been laid out: its content does not exist before it is shown.
    private void OnRevealRequested(object? sender, string label) => Dispatcher.UIThread.Post(() => FocusSetting(label), DispatcherPriority.Background);

    /// <summary>Puts the keyboard on the row with this label, so the arrow keys change it at once.</summary>
    private void FocusSetting(string label)
    {
        var row = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c switch
        {
            NumberSlider n => n.Header == label,
            ColorField f => f.Header == label,
            Panel p => p.Children.OfType<TextBlock>().Any(t => t.Text == label),
            _ => false,
        });
        if (row is null)
        {
            return;
        }

        row.BringIntoView();
        row.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(i => i.Focusable && i.IsEffectivelyVisible && i.IsEffectivelyEnabled)?.Focus(NavigationMethod.Tab);
    }
}
