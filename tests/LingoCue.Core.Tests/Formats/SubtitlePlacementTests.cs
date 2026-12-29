using LingoCue.Core.Fonts;
using LingoCue.Core.Formats;
using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Tests.Formats;

public class SubtitlePlacementTests
{
    private const double Snap = 20;
    private static readonly TimeSpan s_at = TimeSpan.FromSeconds(1);

    // Every line is 400 wide: the numbers below can be checked by hand.
    private sealed class FixedWidth(double width) : ITextMeasurer
    {
        public double? LongestLineWidth(string text, SubtitleStyle style) => width;
    }

    private static (Project Project, SubtitleTrack Track) Sample(SubtitleStyle? style = null, string text = "bir satır")
    {
        var project = new Project { Style = style ?? new SubtitleStyle() };
        var track = project.EnsureActiveTrack();
        track.AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(3), text);
        return (project, track);
    }

    private static SubtitleBlock Block(SubtitleStyle? style = null, string text = "bir satır")
    {
        var (project, track) = Sample(style, text);
        return SubtitlePlacement.BlockAt(project, track, s_at, 1920, 1080, new FixedWidth(400)).ShouldNotBeNull();
    }

    [Fact]
    public void The_block_sits_where_the_margins_put_it()
    {
        var block = Block(); // 48 px text, margin 40, centered

        (block.X, block.Y, block.Width, block.Height).ShouldBe((760, 1080 - 40 - 48, 400, 48));
    }

    [Theory]
    [InlineData(1, 60, 992)]
    [InlineData(3, 1920 - 60 - 400, 992)]
    [InlineData(8, 760, 40)]
    [InlineData(5, 760, 516)]
    public void The_block_follows_the_alignment(int alignment, double x, double y)
    {
        var block = Block(new SubtitleStyle { Alignment = alignment });

        (block.X, block.Y).ShouldBe((x, y));
    }

    [Fact]
    public void Nothing_to_grab_between_two_lines()
    {
        var (project, track) = Sample();

        SubtitlePlacement.BlockAt(project, track, TimeSpan.FromSeconds(5), 1920, 1080).ShouldBeNull();
    }

    [Fact]
    public void A_line_with_its_own_position_cannot_be_grabbed()
    {
        var (project, track) = Sample(text: @"{\pos(10,20)}tabela");

        SubtitlePlacement.BlockAt(project, track, s_at, 1920, 1080).ShouldBeNull();
    }

    [Fact]
    public void Dragging_up_grows_the_bottom_margin_and_sideways_shifts_both_side_margins()
    {
        var style = new SubtitleStyle { MarginL = 200, MarginR = 200 };

        var move = SubtitlePlacement.Move(style, Block(style), 100, -200, Snap);

        (move.Style.Alignment, move.Style.MarginV, move.Style.MarginL, move.Style.MarginR).ShouldBe((2, 240, 300, 100));
        (move.CenteredX, move.CenteredY, move.SafeX, move.SafeY).ShouldBe((false, false, false, false));
    }

    [Fact]
    public void The_dragged_block_ends_up_exactly_where_it_was_dropped()
    {
        var style = new SubtitleStyle();
        var start = Block(style);

        var move = SubtitlePlacement.Move(style, start, -300, -350, Snap);
        var end = Block(move.Style);

        (end.X, end.Y).ShouldBe((start.X - 300, start.Y - 350));
    }

    [Fact]
    public void Crossing_the_middle_anchors_the_text_to_the_top()
    {
        var style = new SubtitleStyle();
        var start = Block(style);

        var move = SubtitlePlacement.Move(style, start, 0, -800, Snap);

        (move.Style.Alignment, move.Style.MarginV).ShouldBe((8, (int)start.Y - 800));
    }

    [Fact]
    public void Near_the_middle_it_snaps_to_the_center_on_both_axes()
    {
        var style = new SubtitleStyle { MarginL = 100, MarginR = 20 };
        var start = Block(style);

        var move = SubtitlePlacement.Move(style, start, -35, 516 - start.Y + 6, Snap);

        (move.CenteredX, move.CenteredY).ShouldBe((true, true));
        (move.Style.Alignment, move.Style.MarginL, move.Style.MarginR).ShouldBe((5, 60, 60));
    }

    [Fact]
    public void Near_the_title_safe_line_it_snaps_to_it()
    {
        var style = new SubtitleStyle();

        var move = SubtitlePlacement.Move(style, Block(style), 0, -5, Snap); // 45, safe is 54

        (move.SafeY, move.Style.MarginV).ShouldBe((true, 54));
    }

    [Fact]
    public void Without_snapping_every_pixel_counts()
    {
        var style = new SubtitleStyle();

        var move = SubtitlePlacement.Move(style, Block(style), 1, -5, 0);

        (move.SafeY, move.CenteredX, move.Style.MarginV, move.Style.MarginL, move.Style.MarginR).ShouldBe((false, false, 45, 61, 59));
    }

    [Theory]
    [InlineData(5000, 5000)]
    [InlineData(-5000, -5000)]
    [InlineData(5000, -5000)]
    public void The_text_cannot_be_dragged_off_the_picture(double dx, double dy)
    {
        var style = new SubtitleStyle();

        var moved = SubtitlePlacement.Move(style, Block(style), dx, dy, Snap).Style;
        var end = Block(moved);

        end.X.ShouldBeGreaterThanOrEqualTo(0);
        (end.X + end.Width).ShouldBeLessThanOrEqualTo(1920);
        end.Y.ShouldBeGreaterThanOrEqualTo(0);
        (end.Y + end.Height).ShouldBeLessThanOrEqualTo(1080);
        // Still room for the line: it must not start to wrap at the edge.
        (1920 - moved.MarginL - moved.MarginR).ShouldBeGreaterThanOrEqualTo(400);
        Math.Min(moved.MarginL, moved.MarginR).ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void Two_languages_never_snap_to_the_middle()
    {
        // In the middle row ASS ignores the vertical margin, so the two texts would cover each other.
        var (project, track) = Sample();
        var second = new SubtitleTrack { Language = "en", Name = "English" };
        second.AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(3), "one line");
        project.Tracks.Add(second);
        project.Presentation = project.Presentation with { Bilingual = project.Presentation.Bilingual with { Enabled = true, SecondaryTrackId = second.Id } };
        var block = SubtitlePlacement.BlockAt(project, track, s_at, 1920, 1080, new FixedWidth(400)).ShouldNotBeNull();
        block.HasSecond.ShouldBeTrue();
        block.Height.ShouldBeGreaterThan(48);

        var move = SubtitlePlacement.Move(project.Style, block, 0, 540 - (block.Height / 2) - block.Y, Snap);

        move.CenteredY.ShouldBeFalse();
        move.Style.Alignment.ShouldNotBe(5);
    }

    [Theory]
    [InlineData(2, 1160, 1360, 2)]   // centered: the center (960) stays, 200 → 400
    [InlineData(1, 460, 660, 1.5)]   // left: the left edge (60) stays, 400 → 600
    [InlineData(3, 1460, 1260, 1.5)] // right: the right edge (1860) stays, the handle is on the left
    public void Resizing_keeps_the_anchored_side_in_place(int alignment, double from, double to, double expected)
    {
        var style = new SubtitleStyle { Alignment = alignment };

        SubtitlePlacement.ResizeFactor(style, Block(style), from, to).ShouldBe(expected, tolerance: 0.001);
    }

    [Theory]
    [InlineData(48, 1.5, 72)]
    [InlineData(48, 100, 300)]
    [InlineData(48, 0.01, 8)]
    public void The_font_size_stays_in_range(double size, double factor, double expected)
        => SubtitlePlacement.ScaledFontSize(size, factor).ShouldBe(expected);
}
