using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LingoCue.App.ViewModels;
using LingoCue.Core.Formats;

namespace LingoCue.App.Views;

/// <summary>
/// Lets the user drag the subtitle on the picture and resize it by a corner. It draws only the frame,
/// the corner and the snap guides; the text itself always comes from libass underneath.
/// </summary>
public sealed class SubtitleHandleOverlay : Control
{
    /// <summary>How close (screen pixels) the text jumps to a guide. Alt turns it off.</summary>
    private const double SnapPixels = 8;

    private const double HandleSize = 10;

    /// <summary>The corner reacts a little beyond its drawn size.</summary>
    private const double HandleReach = 9;

    public static readonly StyledProperty<double> VideoWidthProperty =
        AvaloniaProperty.Register<SubtitleHandleOverlay, double>(nameof(VideoWidth));

    public static readonly StyledProperty<double> VideoHeightProperty =
        AvaloniaProperty.Register<SubtitleHandleOverlay, double>(nameof(VideoHeight));

    public static readonly StyledProperty<SubtitleHandlesViewModel?> HandlesProperty =
        AvaloniaProperty.Register<SubtitleHandleOverlay, SubtitleHandlesViewModel?>(nameof(Handles));

    private static readonly Color s_accent = Color.FromRgb(0x5B, 0x9B, 0xFF);
    private static readonly IBrush s_accentBrush = new SolidColorBrush(s_accent);
    private static readonly IPen s_frame = new Pen(new SolidColorBrush(s_accent, 0.7), 1, DashStyle.Dash);
    private static readonly IPen s_activeFrame = new Pen(s_accentBrush, 1.5);
    private static readonly IPen s_handleEdge = new Pen(Brushes.White, 1.5);
    private static readonly IPen s_guide = new Pen(new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)), 1);

    private static readonly Cursor s_moveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor s_risingCursor = new(StandardCursorType.TopRightCorner);
    private static readonly Cursor s_fallingCursor = new(StandardCursorType.TopLeftCorner);

    private enum Drag
    {
        None,
        Move,
        Resize,
    }

    private Drag _drag;
    private Point _pressed;
    private SubtitleMove? _move;

    static SubtitleHandleOverlay()
    {
        AffectsRender<SubtitleHandleOverlay>(VideoWidthProperty, VideoHeightProperty, HandlesProperty, IsPointerOverProperty, IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<SubtitleHandleOverlay>(true);
    }

    public double VideoWidth
    {
        get => GetValue(VideoWidthProperty);
        set => SetValue(VideoWidthProperty, value);
    }

    public double VideoHeight
    {
        get => GetValue(VideoHeightProperty);
        set => SetValue(VideoHeightProperty, value);
    }

    public SubtitleHandlesViewModel? Handles
    {
        get => GetValue(HandlesProperty);
        set => SetValue(HandlesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HandlesProperty)
        {
            var (old, current) = change.GetOldAndNewValue<SubtitleHandlesViewModel?>();
            if (old is not null)
            {
                old.Invalidated -= OnInvalidated;
            }

            if (current is not null)
            {
                current.Invalidated += OnInvalidated;
            }
        }
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        if (IsPointerOver || IsFocused || _drag != Drag.None)
        {
            InvalidateVisual();
        }
    }

    // ---------------------------------------------------------------- drawing

    public override void Render(DrawingContext context)
    {
        // Something must be drawn for the control to receive the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var active = _drag != Drag.None || IsFocused;
        if ((!active && !IsPointerOver) || Handles?.CurrentBlock() is not { } block)
        {
            return;
        }

        var picture = SafeAreaOverlay.PictureRect(Bounds.Size, VideoWidth, VideoHeight);
        if (picture.Width <= 0)
        {
            return;
        }

        DrawGuides(context, picture, block);
        var frame = Frame(picture, block);
        context.DrawRectangle(null, active ? s_activeFrame : s_frame, frame, 3, 3);
        var handle = HandleCenter(frame, block);
        context.DrawRectangle(s_accentBrush, s_handleEdge, new Rect(handle.X - (HandleSize / 2), handle.Y - (HandleSize / 2), HandleSize, HandleSize), 2, 2);
    }

    private void DrawGuides(DrawingContext context, Rect picture, SubtitleBlock block)
    {
        if (_drag != Drag.Move || _move is not { } move)
        {
            return;
        }

        if (move.CenteredX)
        {
            context.DrawLine(s_guide, new Point(picture.Center.X, picture.Top), new Point(picture.Center.X, picture.Bottom));
        }

        if (move.CenteredY)
        {
            context.DrawLine(s_guide, new Point(picture.Left, picture.Center.Y), new Point(picture.Right, picture.Center.Y));
        }

        if (move.SafeX)
        {
            var inset = picture.Width * SubtitlePlacement.SafeMargin;
            var x = IsRightAligned(move) ? picture.Right - inset : picture.Left + inset;
            context.DrawLine(s_guide, new Point(x, picture.Top), new Point(x, picture.Bottom));
        }

        if (move.SafeY)
        {
            var inset = picture.Height * SubtitlePlacement.SafeMargin;
            var y = block.Y + (block.Height / 2) < block.CanvasHeight / 2.0 ? picture.Top + inset : picture.Bottom - inset;
            context.DrawLine(s_guide, new Point(picture.Left, y), new Point(picture.Right, y));
        }
    }

    private static bool IsRightAligned(SubtitleMove move) => move.Style.Alignment % 3 == 0;

    /// <summary>The block with its outline or box, in control coordinates.</summary>
    private static Rect Frame(Rect picture, SubtitleBlock block)
    {
        var scale = picture.Width / block.CanvasWidth;
        return new Rect(
            picture.X + ((block.X - block.EdgeX) * scale),
            picture.Y + ((block.Y - block.EdgeY) * scale),
            (block.Width + (2 * block.EdgeX)) * scale,
            (block.Height + (2 * block.EdgeY)) * scale).Inflate(3);
    }

    /// <summary>The corner that moves when the text grows: away from the side and edge it is anchored to.</summary>
    private Point HandleCenter(Rect frame, SubtitleBlock block)
    {
        var inTopHalf = block.Y + (block.Height / 2) < (block.CanvasHeight / 2.0) - 1;
        var alignment = Handles?.Alignment ?? 2;
        return new Point(alignment % 3 == 0 ? frame.Left : frame.Right, inTopHalf ? frame.Bottom : frame.Top);
    }

    // ---------------------------------------------------------------- pointer

    private (Drag Kind, double Scale, Cursor? Cursor) Hit(Point point)
    {
        var picture = SafeAreaOverlay.PictureRect(Bounds.Size, VideoWidth, VideoHeight);
        if (picture.Width <= 0 || Handles?.CurrentBlock() is not { } block)
        {
            return (Drag.None, 1, null);
        }

        var scale = picture.Width / block.CanvasWidth;
        var frame = Frame(picture, block);
        var handle = HandleCenter(frame, block);
        if (Math.Abs(point.X - handle.X) <= HandleReach && Math.Abs(point.Y - handle.Y) <= HandleReach)
        {
            var rising = (handle.X > frame.Center.X) == (handle.Y < frame.Center.Y);
            return (Drag.Resize, scale, rising ? s_risingCursor : s_fallingCursor);
        }

        return frame.Contains(point) ? (Drag.Move, scale, s_moveCursor) : (Drag.None, scale, null);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetPosition(this);
        var (kind, _, _) = Hit(point);
        if (kind == Drag.None || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Handles?.Begin() != true)
        {
            return;
        }

        _drag = kind;
        _pressed = point;
        _move = null;
        Focus(NavigationMethod.Pointer);
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_drag == Drag.None)
        {
            Cursor = Hit(point).Cursor;
            return;
        }

        var picture = SafeAreaOverlay.PictureRect(Bounds.Size, VideoWidth, VideoHeight);
        if (Handles is not { } handles || handles.CurrentBlock() is not { } block || picture.Width <= 0)
        {
            return;
        }

        var scale = picture.Width / block.CanvasWidth;
        if (_drag == Drag.Resize)
        {
            handles.ResizeTo((_pressed.X - picture.X) / scale, (point.X - picture.X) / scale);
        }
        else
        {
            var (dx, dy) = ((point.X - _pressed.X) / scale, (point.Y - _pressed.Y) / scale);
            _move = handles.MoveBy(dx, dy, e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 0 : SnapPixels / scale);
        }

        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != Drag.None)
        {
            EndDrag();
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        if (_drag == Drag.None)
        {
            return;
        }

        _drag = Drag.None;
        _move = null;
        Handles?.End();
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- keyboard

    /// <summary>Arrow keys move the text by 2 script pixels, with Shift by 20.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 20 : 2;
        var (dx, dy) = e.Key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            Key.Down => (0, step),
            _ => (0, 0),
        };
        if ((dx != 0 || dy != 0) && Handles is { } handles)
        {
            handles.Nudge(dx, dy);
            e.Handled = true;
        }
    }
}
