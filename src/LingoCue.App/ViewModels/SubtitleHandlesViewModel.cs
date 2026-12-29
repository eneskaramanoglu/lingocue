using LingoCue.Core.Formats;

namespace LingoCue.App.ViewModels;

/// <summary>
/// The subtitle as something to grab on the picture: where it is now, and what a drag, a resize or an
/// arrow key does to it. Coordinates are script pixels (see <see cref="SubtitleBlock"/>).
/// </summary>
public sealed class SubtitleHandlesViewModel(StyleEditorViewModel style, Func<SubtitleBlock?> findBlock)
{
    private SubtitleBlock? _start;

    /// <summary>ASS alignment (numpad) of the project style.</summary>
    public int Alignment => style.Alignment;

    /// <summary>The picture or the style changed: the frame may sit elsewhere now.</summary>
    public event EventHandler? Invalidated;

    /// <summary>The text on screen right now; null when there is none.</summary>
    public SubtitleBlock? CurrentBlock() => findBlock();

    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    /// <summary>Starts a drag on the block shown now; false when there is nothing to grab.</summary>
    public bool Begin()
    {
        _start = findBlock();
        if (_start is null)
        {
            return false;
        }

        style.BeginGesture();
        return true;
    }

    public SubtitleMove? MoveBy(double dx, double dy, double snapDistance)
        => _start is { } block ? style.MoveBy(block, dx, dy, snapDistance) : null;

    public void ResizeTo(double startX, double currentX)
    {
        if (_start is { } block && style.CurrentStyle is { } current)
        {
            style.ScaleBy(block, SubtitlePlacement.ResizeFactor(current, block, startX, currentX));
        }
    }

    public void End()
    {
        _start = null;
        style.EndGesture();
    }

    /// <summary>One arrow key press.</summary>
    public void Nudge(double dx, double dy)
    {
        if (findBlock() is { } block)
        {
            style.MoveBy(block, dx, dy, 0);
        }
    }
}
