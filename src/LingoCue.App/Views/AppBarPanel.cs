using Avalonia;
using Avalonia.Controls;

namespace LingoCue.App.Views;

/// <summary>
/// The title bar's layout: three children (left, center, right). The center one sits in the middle of the window
/// as long as there is room, moves aside when the others need the space, and the left one gives way first.
/// </summary>
public sealed class AppBarPanel : Panel
{
    /// <summary>Space taken by the system: the window buttons on Windows (right), on a Mac the three lights (left).</summary>
    public static readonly StyledProperty<Thickness> InsetProperty = AvaloniaProperty.Register<AppBarPanel, Thickness>(nameof(Inset));

    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<AppBarPanel, double>(nameof(Spacing), 12);

    static AppBarPanel() => AffectsMeasure<AppBarPanel>(InsetProperty, SpacingProperty);

    public Thickness Inset
    {
        get => GetValue(InsetProperty);
        set => SetValue(InsetProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 3)
        {
            return default;
        }

        var (left, center, right) = (Children[0], Children[1], Children[2]);
        var unlimited = new Size(double.PositiveInfinity, availableSize.Height);
        center.Measure(unlimited);
        right.Measure(unlimited);
        var room = availableSize.Width - Inset.Left - Inset.Right - center.DesiredSize.Width - right.DesiredSize.Width - (2 * Spacing);
        left.Measure(new Size(Math.Max(0, room), availableSize.Height));
        var height = Math.Max(left.DesiredSize.Height, Math.Max(center.DesiredSize.Height, right.DesiredSize.Height));
        var width = double.IsInfinity(availableSize.Width)
            ? left.DesiredSize.Width + center.DesiredSize.Width + right.DesiredSize.Width + (2 * Spacing) + Inset.Left + Inset.Right
            : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 3)
        {
            return finalSize;
        }

        var (left, center, right) = (Children[0], Children[1], Children[2]);
        var rightX = finalSize.Width - Inset.Right - right.DesiredSize.Width;
        var centerX = CenterPosition(finalSize.Width, center.DesiredSize.Width, Inset.Left + left.DesiredSize.Width + Spacing, rightX - Spacing);
        left.Arrange(new Rect(Inset.Left, 0, Math.Max(0, Math.Min(left.DesiredSize.Width, centerX - Spacing - Inset.Left)), finalSize.Height));
        center.Arrange(new Rect(centerX, 0, center.DesiredSize.Width, finalSize.Height));
        right.Arrange(new Rect(rightX, 0, right.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    /// <summary>The middle of the window, moved into the free space between the two sides; the right side wins.</summary>
    internal static double CenterPosition(double width, double center, double from, double to)
        => Math.Min(Math.Max((width - center) / 2, from), to - center);
}

/// <summary>What the title bar shows at a window width: words leave before icons, the menu folds into ☰ last.</summary>
internal readonly record struct AppBarDensity(bool SearchWords, bool FullMenu, bool AppName)
{
    /// <param name="menuInWindow">False on a Mac, where the menu is in the system bar and leaves room here.</param>
    public static AppBarDensity For(double width, bool menuInWindow)
        => menuInWindow
            ? new(width >= 1520, width >= 1310, width >= 1080)
            : new(width >= 1120, false, width >= 1040);
}
