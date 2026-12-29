using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;
using LingoCue.Core.Formats;
using LingoCue.Core.Projects;

namespace LingoCue.App.Tests;

public class SubtitleHandleTests
{
    private sealed class Fixture
    {
        public Fixture()
        {
            Project = new Project();
            var track = Project.EnsureActiveTrack();
            track.AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(5), "Altyazıyı tut ve taşı");
            Style = StyleEditorViewModel.CreateDesignInstance();
            Style.Load(Project, track, null);
            Style.GestureStarted += (_, _) => Log.Add("start");
            Style.GestureEnded += (_, _) => Log.Add("end");
            Style.Changed += (_, _) => Changes++;
            Handles = new SubtitleHandlesViewModel(Style, () => SubtitlePlacement.BlockAt(Project, track, At, 1920, 1080));

            // The control has the size of the picture at half scale: 1 screen pixel = 2 script pixels.
            var overlay = new SubtitleHandleOverlay { VideoWidth = 1920, VideoHeight = 1080, Handles = Handles };
            Window = new Window { Width = 960, Height = 540, Content = overlay };
            Window.Show();
        }

        public TimeSpan At { get; set; } = TimeSpan.FromSeconds(1);

        public Project Project { get; }

        public StyleEditorViewModel Style { get; }

        public SubtitleHandlesViewModel Handles { get; }

        public Window Window { get; }

        public List<string> Log { get; } = [];

        public int Changes { get; private set; }

        public Point TextCenter()
        {
            var b = Handles.CurrentBlock()!;
            return new Point((b.X + (b.Width / 2)) / 2, (b.Y + (b.Height / 2)) / 2);
        }

        public void Drag(Point from, Vector by, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseMove(from, modifiers);
            Window.MouseDown(from, MouseButton.Left, modifiers);
            for (var i = 1; i <= 4; i++)
            {
                Window.MouseMove(from + (by * (i / 4.0)), modifiers | RawInputModifiers.LeftMouseButton);
            }

            Window.MouseUp(from + by, MouseButton.Left, modifiers);
        }
    }

    [Fact]
    public Task Dragging_the_text_moves_the_project_style_as_one_gesture() => Headless.Run(() =>
    {
        var f = new Fixture();

        f.Drag(f.TextCenter(), new Vector(0, -100));

        f.Project.Style.MarginV.ShouldBe(240); // 40 + 100 px × 2
        f.Style.MarginV.ShouldBe(240); // the panel shows it too
        f.Log.ShouldBe(["start", "end"]);
        f.Changes.ShouldBeGreaterThan(1); // the preview follows on the way
    });

    [Fact]
    public Task Alt_turns_snapping_off() => Headless.Run(() =>
    {
        var f = new Fixture();
        f.Drag(f.TextCenter(), new Vector(0, -5));
        f.Project.Style.MarginV.ShouldBe(54); // the title-safe line

        var g = new Fixture();
        g.Drag(g.TextCenter(), new Vector(0, -5), RawInputModifiers.Alt);
        g.Project.Style.MarginV.ShouldBe(50);
    });

    [Fact]
    public Task The_corner_changes_the_font_size() => Headless.Run(() =>
    {
        var f = new Fixture();
        var b = f.Handles.CurrentBlock()!;
        var corner = new Point(((b.X + b.Width + b.EdgeX) / 2) + 3, ((b.Y - b.EdgeY) / 2) - 3);

        f.Drag(corner, new Vector(b.Width / 8, 0)); // half of the half width (at half scale): 1.5 times as large

        f.Project.Style.FontSize.ShouldBeInRange(70, 73);
        f.Project.Style.MarginV.ShouldBe(40);
        f.Log.ShouldBe(["start", "end"]);
    });

    [Fact]
    public Task Nothing_happens_beside_the_text_or_without_a_line() => Headless.Run(() =>
    {
        var f = new Fixture();
        f.Drag(new Point(100, 100), new Vector(50, 50));
        f.At = TimeSpan.FromSeconds(30);
        f.Drag(new Point(480, 508), new Vector(50, -50));

        f.Changes.ShouldBe(0);
        f.Log.ShouldBeEmpty();
    });

    [Fact]
    public Task Arrow_keys_nudge_the_text() => Headless.Run(() =>
    {
        var f = new Fixture();
        ((Control)f.Window.Content!).Focus();

        f.Window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        f.Window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);

        (f.Project.Style.MarginV, f.Project.Style.MarginL, f.Project.Style.MarginR).ShouldBe((42, 80, 40));
    });

    [Fact]
    public void Box_opacity_is_the_alpha_of_the_box_color()
    {
        var f = StyleEditorViewModel.CreateDesignInstance();
        f.BoxOpacity.ShouldBe(63); // alpha 160

        f.BoxOpacity = 100;
        f.BoxColor.A.ShouldBe((byte)255);
        f.BoxOpacity = 0;
        f.BoxColor.A.ShouldBe((byte)0);
    }
}
