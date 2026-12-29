using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;
using LingoCue.Core.Projects;

namespace LingoCue.App.Tests;

public class StylePanelTests
{
    private static (Window Window, StyleEditorViewModel Style, Project Project) Panel()
    {
        var project = new Project();
        var track = project.EnsureActiveTrack();
        track.AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(5), "satır");
        var style = StyleEditorViewModel.CreateDesignInstance();
        style.Load(project, track, null);
        var window = new Window { Width = 520, Height = 800, Content = new StyleEditorView { DataContext = style } };
        window.Show();
        return (window, style, project);
    }

    [Fact]
    public Task Every_section_shows_its_settings_and_changes_nothing_by_being_opened() => Headless.Run(() =>
    {
        var (window, style, project) = Panel();
        style.SelectedBackground = style.BackgroundChoices[1]; // the box rows are hidden without a box
        var before = ProjectSerializer.Serialize(project);
        var labels = new Dictionary<StyleSection, string[]>();

        foreach (var section in Enum.GetValues<StyleSection>())
        {
            style.SelectedSection = (int)section;
            Dispatcher.UIThread.RunJobs();
            labels[section] = [.. window.GetVisualDescendants().OfType<NumberSlider>().Where(n => n.IsEffectivelyVisible).Select(n => n.Header!)];
        }

        labels[StyleSection.Templates].ShouldBeEmpty();
        labels[StyleSection.Text].ShouldBe(["Boyut", "Harf aralığı", "Kontur kalınlığı", "Gölge"]);
        labels[StyleSection.Box].ShouldBe(["Opaklık (%)", "Yatay iç boşluk", "Dikey iç boşluk", "Köşe yuvarlaklığı", "Çerçeve kalınlığı"]);
        labels[StyleSection.Position].ShouldBe(["Alt/üst boşluk", "Sol boşluk", "Sağ boşluk"]);
        labels[StyleSection.Effects].ShouldBe(["Belirme (ms)", "Kaybolma (ms)"]);
        labels[StyleSection.Languages].ShouldBe(["Boyut", "Aradaki boşluk"]);
        ProjectSerializer.Serialize(project).ShouldBe(before);
    });

    [Fact]
    public Task Reveal_opens_the_tab_and_puts_the_keyboard_on_the_setting() => Headless.Run(() =>
    {
        var (window, style, project) = Panel();

        style.Reveal(StyleSection.Position, "Alt/üst boşluk");
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);

        style.SelectedSection.ShouldBe((int)StyleSection.Position);
        project.Style.MarginV.ShouldBe(41);
    });

    [Fact]
    public Task A_swatch_sets_the_color_and_keeps_the_transparency() => Headless.Run(() =>
    {
        var field = new ColorField { Header = "Kutu rengi", Color = Color.FromArgb(160, 0, 0, 0) };
        var window = new Window { Width = 520, Height = 80, Content = field };
        window.Show();
        var swatches = field.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("swatch")).ToList();
        swatches.Count.ShouldBe(ColorField.Presets.Count);
        swatches.Single(s => s.Classes.Contains("selected")).Tag.ShouldBe(Colors.Black);

        var yellow = swatches[1];
        var at = yellow.TranslatePoint(new Point(11, 11), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);

        field.Color.ShouldBe(Color.FromArgb(160, 0xFF, 0xE1, 0x4D));
        yellow.Classes.ShouldContain("selected");
    });
}
