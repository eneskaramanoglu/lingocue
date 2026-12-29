using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;

namespace LingoCue.App.Tests;

public class TitleBarTests
{
    [Theory]
    [InlineData(1500, 300, 400, 1000, 600)]  // room on both sides: the middle of the window
    [InlineData(1500, 300, 700, 1000, 700)]  // a long left side pushes it right
    [InlineData(1000, 300, 200, 540, 240)]   // the right side wins over both
    public void The_workflow_stays_in_the_middle_until_it_would_touch_a_side(double width, double center, double from, double to, double expected)
        => AppBarPanel.CenterPosition(width, center, from, to).ShouldBe(expected);

    [Fact]
    public Task Narrow_windows_cut_the_left_side_and_never_overlap() => Headless.Run(() =>
    {
        var name = new TextBlock { Text = "çok uzun bir proje adı, sığmayacak kadar uzun.lingocue", TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        var center = new Border { Width = 320 };
        var right = new Border { Width = 280 };
        var panel = new AppBarPanel { Inset = new Thickness(14, 0, 147, 0), Children = { name, center, right } };
        var window = new Window { Width = 980, Height = 52, Content = panel };
        window.Show();

        name.Bounds.Right.ShouldBeLessThan(center.Bounds.X);
        center.Bounds.Right.ShouldBeLessThan(right.Bounds.X);
        right.Bounds.Right.ShouldBe(980 - 147);
        center.Bounds.Width.ShouldBe(320);
    });

    [Fact]
    public void Words_leave_before_the_menu_folds()
    {
        AppBarDensity.For(1536, menuInWindow: true).ShouldBe(new AppBarDensity(true, true, true));
        AppBarDensity.For(1400, menuInWindow: true).ShouldBe(new AppBarDensity(false, true, true));
        AppBarDensity.For(1200, menuInWindow: true).ShouldBe(new AppBarDensity(false, false, true));
        AppBarDensity.For(980, menuInWindow: true).ShouldBe(new AppBarDensity(false, false, false));
        AppBarDensity.For(1200, menuInWindow: false).ShouldBe(new AppBarDensity(true, false, true)); // a Mac has the menu elsewhere
    }
}

public class AppMenuTests
{
    private static List<string> Titles(IEnumerable<MenuEntry> entries) => [.. entries.Select(e => e.Header.Replace("_", "", StringComparison.Ordinal))];

    private static MenuEntry Find(IReadOnlyList<MenuEntry> menu, string top, string title)
        => menu.Single(e => e.Header.Replace("_", "", StringComparison.Ordinal) == top).Children!().Single(e => e.Header.Replace("_", "", StringComparison.Ordinal) == title);

    [Fact]
    public void Windows_keeps_its_menus_and_a_mac_moves_three_entries_to_the_application_menu()
    {
        var vm = MainViewModel.CreateDesignInstance();

        Titles(AppMenu.Entries(vm, mac: false)).ShouldBe(["Dosya", "Düzen", "Altyazı", "Ayarlar", "Yardım"]);
        var mac = AppMenu.Entries(vm, mac: true);
        Titles(mac).ShouldBe(["Dosya", "Düzen", "Altyazı", "Görünüm", "Yardım"]);
        var all = mac.SelectMany(e => Titles(e.Children!())).ToList();
        all.ShouldNotContain("Tercihler…");
        all.ShouldNotContain("LingoCue hakkında");
        all.ShouldNotContain("Güncellemeleri denetle");
        Titles(mac[^1].Children!())[^1].ShouldNotBe("-"); // no line left over at the end
    }

    [Fact]
    public Task The_application_menu_gets_its_commands_later() => Headless.Run(() =>
    {
        var vm = MainViewModel.CreateDesignInstance();
        var menu = AppMenu.CreateApplicationMenu();

        AppMenu.ConnectApplicationMenu(menu, vm);

        var items = menu.Items.OfType<NativeMenuItem>().Where(i => i.Command is not null).ToDictionary(i => i.Header!, i => i.Command);
        items["LingoCue Hakkında"].ShouldBe(vm.OpenAboutCommand);
        items["Güncellemeleri Denetle…"].ShouldBe(vm.CheckForUpdatesCommand);
        items["Tercihler…"].ShouldBe(vm.PreferencesCommand);
    });

    [Theory]
    [InlineData("Ctrl+O", Key.O, KeyModifiers.Meta)]
    [InlineData("Ctrl+Shift+S", Key.S, KeyModifiers.Meta | KeyModifiers.Shift)]
    public void A_mac_uses_command_for_control(string keys, Key key, KeyModifiers modifiers)
        => AppMenu.MacGesture(keys).ShouldBe(new KeyGesture(key, modifiers));

    [Fact]
    public void A_shortcut_without_control_stays_out_of_the_system_menu()
        => AppMenu.MacGesture("Alt+Left").ShouldBeNull(); // ⌥← moves the caret by a word while typing

    [Fact]
    public void Undo_can_be_replaced_for_the_mac()
    {
        var own = new RelayCommand(() => { });

        Find(AppMenu.Entries(MainViewModel.CreateDesignInstance(), mac: true, undo: own), "Düzen", "Geri al").Command.ShouldBe(own);
    }

    [Fact]
    public Task Recent_files_keep_their_underscores_and_an_empty_list_is_greyed_out() => Headless.Run(() =>
    {
        var vm = MainViewModel.CreateDesignInstance();
        var recent = () => AppMenu.ToNativeMenu(AppMenu.Entries(vm, mac: true)).Items.OfType<NativeMenuItem>().First()
            .Menu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Son açılanlar");
        recent().IsEnabled.ShouldBeFalse();

        vm.RecentFiles.Add(new RecentFileItem(Path.Combine("klasor", "DJI_0079_D.MP4"), new RelayCommand<string>(_ => { })));

        recent().IsEnabled.ShouldBeTrue();
        recent().Menu!.Items.OfType<NativeMenuItem>().Single().Header!.ShouldStartWith("DJI_0079_D.MP4");
    });

    [Fact]
    public Task Menu_items_can_be_built_twice_for_the_bar_and_the_folded_menu() => Headless.Run(() =>
    {
        var entries = AppMenu.Entries(MainViewModel.CreateDesignInstance(), mac: false);
        var bar = new Menu { ItemsSource = AppMenu.ToMenuItems(entries) };
        var folded = new Menu { ItemsSource = AppMenu.ToMenuItems(entries) };
        var window = new Window { Content = new StackPanel { Children = { bar, folded } } };

        window.Show();

        bar.ItemCount.ShouldBe(5);
        folded.ItemCount.ShouldBe(5);
    });
}
