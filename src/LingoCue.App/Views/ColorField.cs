using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace LingoCue.App.Views;

/// <summary>
/// One color setting on a row: label, the colors subtitles usually have as one-click swatches, and the
/// full color picker for the rest. A swatch keeps the current transparency.
/// </summary>
[TemplatePart(PartSwatches, typeof(Panel))]
public sealed class ColorField : TemplatedControl
{
    private const string PartSwatches = "PART_Swatches";

    public static readonly StyledProperty<string?> HeaderProperty = AvaloniaProperty.Register<ColorField, string?>(nameof(Header));

    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<ColorField, Color>(nameof(Color), Colors.White, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Name (tooltip and screen reader) and color, in the order shown.</summary>
    internal static IReadOnlyList<(string Name, Color Color)> Presets { get; } =
    [
        (Strings.White, Color.FromRgb(0xFF, 0xFF, 0xFF)),
        (Strings.Yellow, Color.FromRgb(0xFF, 0xE1, 0x4D)),
        (Strings.Cyan, Color.FromRgb(0x7F, 0xE3, 0xFF)),
        (Strings.Green, Color.FromRgb(0x7C, 0xE0, 0x8A)),
        (Strings.Black, Color.FromRgb(0x00, 0x00, 0x00)),
    ];

    private Panel? _swatches;

    public string? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _swatches = e.NameScope.Find<Panel>(PartSwatches);
        if (_swatches is null)
        {
            return;
        }

        _swatches.Children.Clear();
        foreach (var (name, color) in Presets)
        {
            var swatch = new Button { Tag = color, Background = new SolidColorBrush(color) };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, name);
            AutomationProperties.SetName(swatch, name);
            swatch.Click += OnSwatchClick;
            _swatches.Children.Add(swatch);
        }

        MarkSelected();
    }

    private void OnSwatchClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Color color })
        {
            SetCurrentValue(ColorProperty, Color.FromArgb(Color.A, color.R, color.G, color.B));
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty)
        {
            MarkSelected();
        }
    }

    private void MarkSelected()
    {
        foreach (var swatch in _swatches?.Children.OfType<Button>() ?? [])
        {
            swatch.Classes.Set("selected", swatch.Tag is Color c && (c.R, c.G, c.B) == (Color.R, Color.G, Color.B));
        }
    }
}
