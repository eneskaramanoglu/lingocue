using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using LingoCue.App.Views;

namespace LingoCue.App.Tests;

public class NumberSliderTests
{
    private sealed class Fixture
    {
        public Fixture(NumberSlider control)
        {
            Control = control;
            control.AddHandler(NumberSlider.GestureStartedEvent, (_, _) => Log.Add("start"));
            control.AddHandler(NumberSlider.GestureCompletedEvent, (_, _) => Log.Add("end"));
            control.PropertyChanged += (_, e) =>
            {
                if (e.Property == NumberSlider.ValueProperty)
                {
                    Values.Add(control.Value);
                }
            };
            Window = new Window { Width = 420, Height = 80, Content = control };
            Window.Show();
        }

        public Window Window { get; }

        public NumberSlider Control { get; }

        public List<string> Log { get; } = [];

        public List<decimal> Values { get; } = [];

        public TextBox Number => Control.GetVisualDescendants().OfType<TextBox>().Single();

        public Slider Slider => Control.GetVisualDescendants().OfType<Slider>().Single();

        public Point Center(Visual visual) => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), Window)!.Value;

        public void Drag(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseDown(from, MouseButton.Left, modifiers);
            for (var i = 1; i <= 5; i++)
            {
                Window.MouseMove(from + ((to - from) * (i / 5.0)), modifiers | RawInputModifiers.LeftMouseButton);
            }

            Window.MouseUp(to, MouseButton.Left, modifiers);
        }
    }

    // 300 px of dragging = the slider's range (0–150), so 1 px is half a unit.
    private static Fixture Size() => new(new NumberSlider { Header = "Boyut", Minimum = 0, Maximum = 300, SliderMaximum = 150, Value = 50, DefaultValue = 48 });

    [Fact]
    public Task Dragging_the_number_changes_the_value_as_one_gesture() => Headless.Run(() =>
    {
        var f = Size();
        var from = f.Center(f.Number);

        f.Drag(from, from + new Vector(40, 0));

        f.Control.Value.ShouldBe(70);
        f.Values.Count.ShouldBeGreaterThan(2); // it follows the pointer, not only the release
        f.Log.ShouldBe(["start", "end"]);
        f.Number.IsFocused.ShouldBeFalse();
    });

    [Fact]
    public Task Shift_makes_the_drag_finer() => Headless.Run(() =>
    {
        var f = Size();
        var from = f.Center(f.Number);

        f.Drag(from, from + new Vector(40, 0), RawInputModifiers.Shift);

        f.Control.Value.ShouldBe(54);
    });

    [Fact]
    public Task Dragging_the_number_goes_past_the_slider_but_not_past_the_limit() => Headless.Run(() =>
    {
        var f = Size();
        var from = f.Center(f.Number);

        f.Drag(from, from + new Vector(240, 0));
        f.Control.Value.ShouldBe(170);
        f.Slider.Value.ShouldBe(150);

        f.Drag(from, from + new Vector(900, 0));
        f.Control.Value.ShouldBe(300);
    });

    [Fact]
    public Task Clicking_the_number_lets_the_user_type() => Headless.Run(() =>
    {
        var f = Size();
        var at = f.Center(f.Number);

        f.Window.MouseDown(at, MouseButton.Left);
        f.Window.MouseUp(at, MouseButton.Left);
        f.Number.IsFocused.ShouldBeTrue();
        f.Log.ShouldBeEmpty();
        f.Window.KeyTextInput("72,5");
        f.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        f.Control.Value.ShouldBe(72.5m);
    });

    [Fact]
    public Task Nonsense_puts_the_old_value_back() => Headless.Run(() =>
    {
        var f = Size();
        f.Number.Focus();
        f.Number.SelectAll();

        f.Window.KeyTextInput("abc");
        f.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        f.Control.Value.ShouldBe(50);
        f.Number.Text.ShouldBe("50");
    });

    [Fact]
    public Task Arrow_keys_step_and_shift_steps_ten() => Headless.Run(() =>
    {
        var f = Size();
        f.Number.Focus();

        f.Window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        f.Control.Value.ShouldBe(51);
        f.Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        f.Control.Value.ShouldBe(41);
    });

    [Fact]
    public Task Dragging_the_slider_is_one_gesture_in_whole_steps() => Headless.Run(() =>
    {
        var f = Size();
        var thumb = f.Center(f.Slider.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single());

        f.Drag(thumb, thumb + new Vector(30, 0));

        f.Control.Value.ShouldBeGreaterThan(50);
        f.Values.ShouldAllBe(v => v == decimal.Truncate(v));
        f.Log.ShouldBe(["start", "end"]);
    });

    [Fact]
    public Task Double_clicking_the_label_restores_the_default() => Headless.Run(() =>
    {
        var f = Size();
        var label = f.Center(f.Control.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Boyut"));

        for (var i = 0; i < 2; i++)
        {
            f.Window.MouseDown(label, MouseButton.Left);
            f.Window.MouseUp(label, MouseButton.Left);
        }

        f.Control.Value.ShouldBe(48);
    });

    [Fact]
    public Task Showing_a_value_outside_the_slider_does_not_change_it() => Headless.Run(() =>
    {
        // An imported style can hold 210 or 47,3: opening the panel must not rewrite it.
        var f = new Fixture(new NumberSlider { Maximum = 300, SliderMinimum = 20, SliderMaximum = 160, Value = 210 });
        f.Control.Value.ShouldBe(210);

        f.Control.Value = 47.3m;

        f.Control.Value.ShouldBe(47.3m);
        f.Values.ShouldBe([47.3m]);
    });

    [Theory]
    [InlineData("2,5", 2.5)]
    [InlineData("2.5", 2.5)]
    [InlineData(" -3 ", -3)]
    public void Comma_and_point_are_both_decimals(string text, double expected) => NumberSlider.Parse(text).ShouldBe((decimal)expected);
}
