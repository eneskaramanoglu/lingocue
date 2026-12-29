using Avalonia.Controls;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

public partial class StyleEditorView : UserControl
{
    public StyleEditorView()
    {
        InitializeComponent();

        // Dragging any slider or number in the panel is one edit (and one undo step) for the view model.
        AddHandler(NumberSlider.GestureStartedEvent, (_, _) => (DataContext as StyleEditorViewModel)?.BeginGesture());
        AddHandler(NumberSlider.GestureCompletedEvent, (_, _) => (DataContext as StyleEditorViewModel)?.EndGesture());
    }
}
