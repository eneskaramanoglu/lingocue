using LingoCue.Core.Fonts;
using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Text;

namespace LingoCue.Core.Formats;

/// <summary>
/// The text shown at one moment, as a rectangle on the script canvas (<see cref="AssScriptBuilder.PlayResFor"/>).
/// An estimate from font metrics: it places the drag frame, it never draws the subtitle.
/// </summary>
/// <param name="EdgeX">Outline or box padding around the text, left and right.</param>
/// <param name="EdgeY">Outline or box padding around the text, above and below.</param>
/// <param name="HasSecond">A second track is shown with it (bilingual mode or a subtitle plan).</param>
public sealed record SubtitleBlock(
    double X, double Y, double Width, double Height, double EdgeX, double EdgeY, int CanvasWidth, int CanvasHeight, bool HasSecond);

/// <summary>A dragged style plus the guides it snapped to.</summary>
public sealed record SubtitleMove(SubtitleStyle Style, bool CenteredX, bool CenteredY, bool SafeX, bool SafeY);

/// <summary>
/// Turns dragging the subtitle on the picture into style values. Only alignment and margins change,
/// the same fields the Konum section edits, so projects and exports need nothing new.
/// </summary>
public static class SubtitlePlacement
{
    /// <summary>Title-safe margin on each side (the 90 % guide).</summary>
    public const double SafeMargin = 0.05;

    public const double MinFontSize = 8;

    public const double MaxFontSize = 300;

    /// <summary>
    /// Where the project style puts the lines shown at <paramref name="time"/>; null when nothing is
    /// shown, or when the line carries its own position (an imported ASS line the style does not move).
    /// </summary>
    public static SubtitleBlock? BlockAt(Project project, SubtitleTrack track, TimeSpan time, int videoWidth, int videoHeight, ITextMeasurer? measurer = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(track);
        var (canvasX, canvasY) = AssScriptBuilder.PlayResFor(videoWidth, videoHeight);
        var (mainCues, secondCues) = AssScriptBuilder.ShownCues(project, track);
        var main = Shown(mainCues, time);
        var second = Shown(secondCues ?? [], time);
        if (main.Concat(second).Any(HasOwnPosition) || (main.Count == 0 && second.Count == 0))
        {
            return null;
        }

        var style = project.Style;
        var bilingual = project.Presentation.Bilingual;
        var secondStyle = bilingual.SecondaryStyle with { Alignment = style.Alignment, MarginL = style.MarginL, MarginR = style.MarginR };
        var upper = project.Presentation.UpperCase;
        var (mainWidth, mainHeight) = Measure(main, style, canvasX, measurer, upper);
        var (secondWidth, secondHeight) = Measure(second, secondStyle, canvasX, measurer, upper);

        var width = Math.Max(mainWidth, secondWidth);
        var height = mainHeight + secondHeight + (main.Count > 0 && second.Count > 0 ? bilingual.Gap : 0);
        var x = (style.Alignment % 3) switch
        {
            1 => style.MarginL,
            0 => canvasX - style.MarginR - width,
            _ => (canvasX + style.MarginL - style.MarginR - width) / 2,
        };
        var y = style.Alignment switch
        {
            >= 7 => style.MarginV,
            >= 4 => (canvasY - height) / 2,
            _ => canvasY - style.MarginV - height,
        };
        var (edgeX, edgeY) = Edges(style);
        return new SubtitleBlock(x, y, width, height, edgeX, edgeY, canvasX, canvasY, second.Count > 0);
    }

    /// <summary>
    /// The style after dragging <paramref name="block"/> by (<paramref name="dx"/>, <paramref name="dy"/>) script pixels.
    /// The left/center/right alignment stays; the vertical one follows the half of the picture the block is in, so
    /// a second line always grows towards the middle.
    /// </summary>
    /// <param name="style">The style when the drag began (not the last one: rounding would add up).</param>
    /// <param name="snapDistance">Script pixels within which the block jumps to a guide; 0 = no snapping.</param>
    public static SubtitleMove Move(SubtitleStyle style, SubtitleBlock block, double dx, double dy, double snapDistance)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(block);
        var (left, right, centeredX, safeX) = MoveX(style, block, dx, snapDistance);

        var y = Math.Clamp(block.Y + dy, 0, Math.Max(0, block.CanvasHeight - block.Height));
        var column = ((style.Alignment - 1) % 3) + 1; // 1 left, 2 center, 3 right
        var fromCenter = y + (block.Height / 2) - (block.CanvasHeight / 2.0);

        // Two tracks cannot be stacked around the middle (ASS ignores the vertical margin there).
        if (!block.HasSecond && dy != 0 && Math.Abs(fromCenter) < snapDistance)
        {
            return new SubtitleMove(style with { Alignment = column + 3, MarginL = left, MarginR = right }, centeredX, true, safeX, false);
        }

        if (dy == 0)
        {
            return new SubtitleMove(style with { MarginL = left, MarginR = right }, centeredX, false, safeX, false);
        }

        var top = fromCenter < 0;
        var margin = top ? y : block.CanvasHeight - y - block.Height;
        var safe = block.CanvasHeight * SafeMargin;
        var safeY = Math.Abs(margin - safe) < snapDistance;
        return new SubtitleMove(
            style with { Alignment = top ? column + 6 : column, MarginV = Round(safeY ? safe : margin), MarginL = left, MarginR = right },
            centeredX, false, safeX, safeY);
    }

    private static (int Left, int Right, bool Centered, bool Safe) MoveX(SubtitleStyle style, SubtitleBlock block, double dx, double snap)
    {
        if (dx == 0)
        {
            return (style.MarginL, style.MarginR, false, false);
        }

        // A little air at the edge: the measured width can be a few pixels short, and a line that no
        // longer fits between the margins would wrap.
        var air = Math.Min(block.CanvasWidth * 0.01, Math.Max(0, (block.CanvasWidth - block.Width) / 2));
        var x = Math.Clamp(block.X + dx, air, Math.Max(air, block.CanvasWidth - block.Width - air));
        var safe = block.CanvasWidth * SafeMargin;
        switch (style.Alignment % 3)
        {
            case 1:
                var safeLeft = Math.Abs(x - safe) < snap;
                x = safeLeft ? safe : x;
                return (Round(x), Round(Math.Min(style.MarginR, block.CanvasWidth - x - block.Width - air)), false, safeLeft);
            case 0:
                var margin = block.CanvasWidth - x - block.Width;
                var safeRight = Math.Abs(margin - safe) < snap;
                margin = safeRight ? safe : margin;
                return (Round(Math.Min(style.MarginL, block.CanvasWidth - margin - block.Width - air)), Round(margin), false, safeRight);
            default:
                // Centered text sits in the middle of the space between the margins: shift both, keeping
                // their sum (the wrapping width) as long as neither would go below zero.
                var shift = x + (block.Width / 2) - (block.CanvasWidth / 2.0);
                var half = (style.MarginL + style.MarginR) / 2.0;
                if (Math.Abs(shift) < snap)
                {
                    return (Round(half), Round(half), true, false);
                }

                return Math.Abs(shift) <= half
                    ? (Round(half + shift), Round(half - shift), false, false)
                    : shift > 0 ? (Round(2 * shift), 0, false, false) : (0, Round(-2 * shift), false, false);
        }
    }

    /// <summary>
    /// How much larger the text gets when the corner handle goes from <paramref name="startX"/> to
    /// <paramref name="currentX"/> (script pixels), measured from the side the alignment keeps in place.
    /// </summary>
    public static double ResizeFactor(SubtitleStyle style, SubtitleBlock block, double startX, double currentX)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(block);
        var anchor = (style.Alignment % 3) switch
        {
            1 => block.X,
            0 => block.X + block.Width,
            _ => block.X + (block.Width / 2),
        };
        var before = startX - anchor;
        return Math.Abs(before) < 1 ? 1 : Math.Max(0.05, (currentX - anchor) / before);
    }

    /// <summary>A font size scaled by a resize, in whole pixels and inside the allowed range.</summary>
    public static double ScaledFontSize(double size, double factor) => Math.Clamp(Math.Round(size * factor), MinFontSize, MaxFontSize);

    private static List<Cue> Shown(IEnumerable<Cue> cues, TimeSpan time) => [.. cues.Where(c => c.Start <= time && c.End > time)];

    private static bool HasOwnPosition(Cue cue)
        => cue.Format is { MarginL: > 0 } or { MarginR: > 0 } or { MarginV: > 0 }
           || cue.Text.Contains(@"\pos", StringComparison.Ordinal) || cue.Text.Contains(@"\move", StringComparison.Ordinal)
           || cue.Text.Contains(@"\an", StringComparison.Ordinal);

    private static (double Width, double Height) Measure(List<Cue> cues, SubtitleStyle style, int canvasX, ITextMeasurer? measurer, bool upperCase)
    {
        double width = 0, height = 0;
        var available = Math.Max(1, canvasX - style.MarginL - style.MarginR);
        var size = style.FontSize * style.ScaleY / 100;
        foreach (var cue in cues)
        {
            var text = SubtitleText.StripTags(cue.Text);
            if (upperCase)
            {
                text = text.ToUpper(LanguageCodes.CultureFor(cue.Language));
            }

            var measured = measurer?.LongestLineWidth(text, style)
                           ?? text.Split('\n').Max(l => l.Length) * size * 0.5 * style.ScaleX / 100;
            width = Math.Max(width, Math.Min(measured, available));
            height += AssScriptBuilder.LineCount(text, style, canvasX) * size;
        }

        return (width, height);
    }

    private static (double X, double Y) Edges(SubtitleStyle style)
    {
        var box = SubtitleBackground.Of(style);
        var frame = box.HasFrame ? box.FrameWidth : 0;
        return box.Kind switch
        {
            BackgroundKind.None => (style.Outline, style.Outline),
            BackgroundKind.Band => (style.Outline, box.PaddingY + frame),
            BackgroundKind.LineBox => (box.PaddingX + frame, box.PaddingY + frame),
            _ => (box.PaddingX + style.Outline + frame, box.PaddingY + style.Outline + frame),
        };
    }

    private static int Round(double value) => (int)Math.Round(Math.Max(0, value));
}
