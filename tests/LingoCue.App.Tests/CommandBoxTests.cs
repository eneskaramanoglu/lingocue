using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;

namespace LingoCue.App.Tests;

public class CommandBoxTests
{
    private readonly List<string> _ran = [];

    private CommandBoxItem Item(string title, string group = "Komut", string? keywords = null, bool canRun = true)
        => new(title, group, () => _ran.Add(title), keywords, CanRun: () => canRun);

    private CommandBoxViewModel Box(params CommandBoxItem[] items)
        => new(() => items, q => Enumerable.Range(1, 20).Select(i => Item($"{q} satırı {i}", "Satır")));

    private static CommandBoxViewModel Opened(CommandBoxViewModel box, string query = "")
    {
        box.ToggleCommand.Execute(null);
        box.Query = query;
        return box;
    }

    [Fact]
    public void An_empty_box_offers_what_can_run_now()
    {
        var box = Opened(Box(Item("Transkribe et…", canRun: false), Item("Düzelt…"), Item("Çevir…")));

        box.Rows.Select(r => r.Title).ShouldBe(["Düzelt…", "Çevir…"]);
        box.SelectedRow.ShouldBe(box.Rows[0]);
    }

    [Fact]
    public void Searching_shows_a_command_that_cannot_run_but_does_not_run_it()
    {
        var box = Opened(Box(Item("Çevir…", canRun: false)), "çevir");
        box.Rows[0].IsEnabled.ShouldBeFalse();

        box.Run(box.Rows[0]);

        _ran.ShouldBeEmpty();
        box.IsOpen.ShouldBeTrue();
    }

    [Fact]
    public void Lines_share_the_list_with_the_other_matches()
    {
        var many = Enumerable.Range(1, 12).Select(i => Item($"ab {i}")).ToArray();

        var box = Opened(Box(many), "ab");

        box.Rows.Count.ShouldBe(CommandBoxViewModel.MaxRows);
        box.Rows.Count(r => r.Group == "Satır").ShouldBe(CommandBoxViewModel.LineRows);

        box.Query = "a"; // one letter would match nearly every line
        box.Rows.ShouldAllBe(r => r.Group == "Komut");
    }

    [Fact]
    public void Opening_again_starts_with_an_empty_query()
    {
        var box = Opened(Box(Item("Düzelt…"), Item("Çevir…")), "zzz");
        box.CloseCommand.Execute(null);

        box.ToggleCommand.Execute(null);

        box.Query.ShouldBeEmpty();
        box.Rows.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("Ctrl+K", "⌘K")]
    [InlineData("Ctrl+Shift+S", "⇧⌘S")]
    [InlineData("Ctrl+Enter", "⌘↩")]
    public void A_mac_shows_its_own_shortcut_signs(string shortcut, string expected)
    {
        MainViewModel.FormatShortcut(shortcut, mac: true).ShouldBe(expected);
        MainViewModel.FormatShortcut(shortcut, mac: false).ShouldBe(shortcut);
    }

    [Fact]
    public Task Typing_arrows_and_enter_run_a_row() => Headless.Run(() =>
    {
        var box = Box(Item("Düzelt…"), Item("Dışa aktar…"), Item("Çevir…"));
        var other = new TextBox();
        var window = new Window { Width = 800, Height = 600, Content = new Panel { Children = { other, new CommandBoxView { DataContext = box } } } };
        window.Show();
        other.Focus();

        box.ToggleCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("d");
        box.Rows.Select(r => r.Title).ShouldBe(["Düzelt…", "Dışa aktar…"]);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        _ran.ShouldBe(["Dışa aktar…"]);
        box.IsOpen.ShouldBeFalse();
        other.IsFocused.ShouldBeTrue(); // back to where the user was
    });

    [Fact]
    public Task A_click_runs_a_row_and_a_click_beside_the_card_closes_the_box() => Headless.Run(() =>
    {
        var box = Box(Item("Düzelt…"), Item("Çevir…"));
        var window = new Window { Width = 800, Height = 600, Content = new CommandBoxView { DataContext = box } };
        window.Show();

        box.ToggleCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var row = window.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is CommandBoxRow { Title: "Çevir…" });
        var at = row.TranslatePoint(new Point(20, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        _ran.ShouldBe(["Çevir…"]);

        box.ToggleCommand.Execute(null);
        window.MouseDown(new Point(10, 590), MouseButton.Left);
        window.MouseUp(new Point(10, 590), MouseButton.Left);
        box.IsOpen.ShouldBeFalse();
        _ran.Count.ShouldBe(1);
    });
}
