using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using LingoCue.App.Services;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

/// <summary>One menu entry, independent of how it is shown. A header holds its access key as <c>_</c>.</summary>
/// <param name="Keys">The shortcut as Windows writes it; a Mac gets ⌘ for Ctrl.</param>
/// <param name="Children">Asked for again when the menu is refreshed (recent files).</param>
public sealed record MenuEntry(
    string Header, ICommand? Command = null, string? Keys = null, object? Parameter = null, string? Tip = null, Func<IReadOnlyList<MenuEntry>>? Children = null)
{
    public static MenuEntry Separator { get; } = new("-");

    public bool IsSeparator => ReferenceEquals(this, Separator);
}

/// <summary>
/// The app's menu, defined once and shown three ways: in the title bar on Windows, under the ☰ button when the
/// window is narrow, and in the system menu bar on a Mac.
/// </summary>
public static class AppMenu
{
    /// <summary>The top level: every entry here has children.</summary>
    /// <param name="mac">About, updates and preferences live in the application menu there (<see cref="ConnectApplicationMenu"/>).</param>
    /// <param name="undo">Replaces the undo command; the Mac needs one that looks at the text box first.</param>
    /// <param name="redo">Same for redo.</param>
    public static IReadOnlyList<MenuEntry> Entries(MainViewModel vm, bool mac, ICommand? undo = null, ICommand? redo = null)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var editor = vm.Editor;
        IReadOnlyList<MenuEntry> themes =
        [
            new("Sistem", vm.SetThemeCommand, Parameter: AppTheme.System),
            new("Açık", vm.SetThemeCommand, Parameter: AppTheme.Light),
            new("Koyu", vm.SetThemeCommand, Parameter: AppTheme.Dark),
        ];

        MenuEntry file = new("_Dosya", Children: () =>
        [
            new("_Video veya Ses Aç…", vm.OpenVideoCommand, "Ctrl+O"),
            new("_Proje Aç…", vm.OpenProjectCommand),
            new("_Son açılanlar", Children: () => [.. vm.RecentFiles.Select(f => new MenuEntry(f.Header.Replace("_", "__", StringComparison.Ordinal), f.Open, Parameter: f.Path, Tip: f.Path))]),
            MenuEntry.Separator,
            new("_Kaydet", vm.SaveProjectCommand, "Ctrl+S"),
            new("_Farklı Kaydet…", vm.SaveProjectAsCommand, "Ctrl+Shift+S"),
            MenuEntry.Separator,
            new("Altyazı _İçe Aktar…", vm.ImportSubtitleCommand, "Ctrl+I"),
            new("_Dışa Aktar…", vm.ExportCommand, "Ctrl+E"),
        ]);

        MenuEntry edit = new("_Düzen", Children: () =>
        [
            new("_Geri al", undo ?? vm.UndoCommand, "Ctrl+Z"),
            new("_Yinele", redo ?? vm.RedoCommand, mac ? "Ctrl+Shift+Z" : "Ctrl+Y"),
            MenuEntry.Separator,
            new("_Ara ya da komut…", vm.CommandBox.ToggleCommand, "Ctrl+K"),
            new("_Bul ve değiştir…", editor?.OpenFindCommand, "Ctrl+F"),
            MenuEntry.Separator,
            new("Yeni satır", editor?.AddCueCommand, "Ctrl+Enter"),
            new("Satırı _böl", editor?.SplitCueCommand, "Ctrl+B"),
            new("Sonrakiyle _birleştir", editor?.MergeWithNextCommand, "Ctrl+M"),
            MenuEntry.Separator,
            new("100 ms geri kaydır", editor?.NudgeBackCommand, "Alt+Left"),
            new("100 ms ileri kaydır", editor?.NudgeForwardCommand, "Alt+Right"),
            new("Başlangıcı oynatma konumuna al   [", editor?.SetStartToPlayheadCommand),
            new("Bitişi oynatma konumuna al   ]", editor?.SetEndToPlayheadCommand),
        ]);

        MenuEntry subtitle = new("_Altyazı", Children: () =>
        [
            new("_Transkribe Et…", vm.TranscribeCommand, "Ctrl+T"),
            new("_Düzelt…", vm.CorrectCommand),
            new("Çe_vir…", vm.TranslateCommand),
            new("Başarısız satırları _yeniden dene", vm.RetryFailedLinesCommand,
                Tip: "Yapay zekânın yanıt vermediği satırları (✕) yeniden gönderir; biten satırlar tekrar ücretlendirilmez."),
            MenuEntry.Separator,
            new("_İzler…", vm.ManageTracksCommand),
            new("_Sözlük ve Bağlam…", vm.EditGlossaryCommand),
            new("S_til", vm.ShowStyleCommand),
        ]);

        MenuEntry view = mac
            ? new("_Görünüm", Children: () => themes)
            : new("A_yarlar", Children: () => [new("_Tercihler…", vm.PreferencesCommand, "Ctrl+OemComma"), new("Te_ma", Children: () => themes)]);

        MenuEntry help = new("_Yardım", Children: () =>
        [
            new("_Kullanım kılavuzu", vm.OpenUserGuideCommand),
            new("_Klavye kısayolları…", vm.OpenShortcutsCommand),
            MenuEntry.Separator,
            .. mac ? Array.Empty<MenuEntry>() : [new("_Güncellemeleri denetle", vm.CheckForUpdatesCommand), MenuEntry.Separator],
            new("_Tanılama paketi oluştur…", vm.CreateDiagnosticsCommand),
            new("_Log klasörünü aç", vm.OpenLogFolderCommand),
            new("_Hata bildir (GitHub)", vm.ReportIssueCommand),
            .. mac ? Array.Empty<MenuEntry>() : [MenuEntry.Separator, new("LingoCue _hakkında", vm.OpenAboutCommand)],
        ]);

        return [file, edit, subtitle, view, help];
    }

    // ---------------------------------------------------------------- in the window (Windows)

    /// <summary>Menu items for a <see cref="Menu"/> or a flyout. New ones each time: a control has one parent.</summary>
    public static IReadOnlyList<Control> ToMenuItems(IEnumerable<MenuEntry> entries) => [.. entries.Select(ToMenuItem)];

    private static Control ToMenuItem(MenuEntry entry)
    {
        if (entry.IsSeparator)
        {
            return new Separator();
        }

        var item = new MenuItem { Header = entry.Header, Command = entry.Command, CommandParameter = entry.Parameter };
        if (entry.Keys is { } keys)
        {
            item.InputGesture = KeyGesture.Parse(keys);
        }

        if (entry.Tip is { } tip)
        {
            ToolTip.SetTip(item, tip);
        }

        if (entry.Children?.Invoke() is { } children)
        {
            item.ItemsSource = ToMenuItems(children);
            item.IsEnabled = children.Count > 0;
        }

        return item;
    }

    // ---------------------------------------------------------------- macOS system menu bar

    public static NativeMenu ToNativeMenu(IEnumerable<MenuEntry> entries)
    {
        var menu = new NativeMenu();
        Fill(menu, entries);
        return menu;
    }

    /// <summary>Replaces the entries of a menu that is already shown (the system keeps the menu object).</summary>
    public static void Fill(NativeMenu menu, IEnumerable<MenuEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(menu);
        menu.Items.Clear();
        foreach (var entry in entries)
        {
            menu.Items.Add(entry.IsSeparator ? new NativeMenuItemSeparator() : ToNativeItem(entry));
        }
    }

    private static NativeMenuItem ToNativeItem(MenuEntry entry)
    {
        // The system menu bar has no access keys.
        var header = entry.Header.Replace("__", "\0", StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal).Replace('\0', '_');
        var item = new NativeMenuItem(header) { CommandParameter = entry.Parameter, Command = entry.Command, ToolTip = entry.Tip, Gesture = MacGesture(entry.Keys) };
        if (entry.Children?.Invoke() is { } children)
        {
            item.Menu = ToNativeMenu(children);
            item.IsEnabled = children.Count > 0;
        }

        return item;
    }

    /// <summary>
    /// ⌘ for Ctrl. The system runs a menu shortcut before the window sees the key, so one without ⌘ is left out:
    /// ⌥← must keep moving the caret by a word while typing (the window handles it elsewhere).
    /// </summary>
    internal static KeyGesture? MacGesture(string? keys)
    {
        if (keys is null || KeyGesture.Parse(keys) is not { } gesture || !gesture.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return null;
        }

        return new KeyGesture(gesture.Key, (gesture.KeyModifiers & ~KeyModifiers.Control) | KeyModifiers.Meta);
    }

    /// <summary>
    /// The menu named after the app on a Mac. It must exist before the first window (Avalonia otherwise puts
    /// "About Avalonia" there), so it is created empty of commands and connected later. Ignored on Windows.
    /// </summary>
    public static NativeMenu CreateApplicationMenu()
    {
        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem("LingoCue Hakkında"));
        menu.Items.Add(new NativeMenuItem("Güncellemeleri Denetle…"));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new NativeMenuItem("Tercihler…") { Gesture = MacGesture("Ctrl+OemComma") });
        return menu;
    }

    public static void ConnectApplicationMenu(NativeMenu menu, MainViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(vm);
        var items = menu.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).ToList();
        foreach (var (item, command) in items.Zip<NativeMenuItem, ICommand>([vm.OpenAboutCommand, vm.CheckForUpdatesCommand, vm.PreferencesCommand]))
        {
            item.Command = command;
        }
    }
}
