using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LingoCue.Core.Formats;
using LingoCue.Core.Subtitles;

namespace LingoCue.App.ViewModels;

/// <summary>Dragging: sliders and numbers in the panel, and the subtitle itself on the picture.</summary>
public sealed partial class StyleEditorViewModel
{
    private SubtitleStyle? _dragStyle;
    private double _dragSecondarySize;

    public SubtitleStyle? CurrentStyle => _project?.Style;

    /// <summary>True between <see cref="BeginGesture"/> and <see cref="EndGesture"/>: the edits belong to one drag.</summary>
    public bool IsGestureActive { get; private set; }

    public event EventHandler? GestureStarted;

    public event EventHandler? GestureEnded;

    public StyleDefaults Defaults { get; } = new();

    /// <summary>Box opacity in percent; the alpha channel of <see cref="BoxColor"/>.</summary>
    public decimal BoxOpacity
    {
        get => ToPercent(BoxColor.A);
        set
        {
            if (value != BoxOpacity)
            {
                var alpha = (byte)Math.Round(Math.Clamp(value, 0, 100) * 2.55m);
                BoxColor = Color.FromArgb(alpha, BoxColor.R, BoxColor.G, BoxColor.B);
            }
        }
    }

    internal static decimal ToPercent(byte alpha) => Math.Round(alpha / 2.55m);

    public void BeginGesture()
    {
        if (IsGestureActive)
        {
            return;
        }

        IsGestureActive = true;
        _dragStyle = _project?.Style;
        _dragSecondarySize = (double)SecondaryFontSize;
        GestureStarted?.Invoke(this, EventArgs.Empty);
    }

    public void EndGesture()
    {
        if (!IsGestureActive)
        {
            return;
        }

        IsGestureActive = false;
        _dragStyle = null;
        GestureEnded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Moves the subtitle by a distance in script pixels, measured from where the drag began (or from
    /// where it is now, for an arrow key). Returns the guides it snapped to.
    /// </summary>
    public SubtitleMove? MoveBy(SubtitleBlock block, double dx, double dy, double snapDistance)
    {
        if ((_dragStyle ?? _project?.Style) is not { } style)
        {
            return null;
        }

        var move = SubtitlePlacement.Move(style, block, dx, dy, snapDistance);
        SetTogether(() =>
        {
            Alignment = move.Style.Alignment;
            MarginV = move.Style.MarginV;
            MarginL = move.Style.MarginL;
            MarginR = move.Style.MarginR;
        });
        return move;
    }

    /// <summary>Scales the text (and the second track's, when it is shown) from the size it had when the drag began.</summary>
    public void ScaleBy(SubtitleBlock block, double factor)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (_dragStyle is not { } style)
        {
            return;
        }

        SetTogether(() =>
        {
            FontSize = (decimal)SubtitlePlacement.ScaledFontSize(style.FontSize, factor);
            if (block.HasSecond)
            {
                SecondaryFontSize = (decimal)SubtitlePlacement.ScaledFontSize(_dragSecondarySize, factor);
            }
        });
    }

    /// <summary>Several properties, one write to the project and one preview refresh.</summary>
    private void SetTogether(Action set)
    {
        _loading = true;
        try
        {
            set();
        }
        finally
        {
            _loading = false;
        }

        WriteToProject();
    }
}
