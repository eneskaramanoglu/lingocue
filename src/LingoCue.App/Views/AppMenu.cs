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
            new(Strings.System, vm.SetThemeCommand, Parameter: AppTheme.System),
            new(Strings.Light, vm.SetThemeCommand, Parameter: AppTheme.Light),
            new(Strings.Dark, vm.SetThemeCommand, Parameter: AppTheme.Dark),
        ];

        MenuEntry file = new(Strings.MenuFile, Children: () =>
        [
            new(Strings.MenuOpenVideo, vm.OpenVideoCommand, "Ctrl+O"),
            new(Strings.MenuOpenProject, vm.OpenProjectCommand),
            new(Strings.MenuRecentFiles, Children: () => [.. vm.RecentFiles.Select(f => new MenuEntry(f.Header.Replace("_", "__", StringComparison.Ordinal), f.Open, Parameter: f.Path, Tip: f.Path))]),
            MenuEntry.Separator,
            new(Strings.MenuSave, vm.SaveProjectCommand, "Ctrl+S"),
            new(Strings.MenuSaveAs, vm.SaveProjectAsCommand, "Ctrl+Shift+S"),
            MenuEntry.Separator,
            new(Strings.MenuImport, vm.ImportSubtitleCommand, "Ctrl+I"),
            new(Strings.MenuExport, vm.ExportCommand, "Ctrl+E"),
        ]);

        MenuEntry edit = new(Strings.MenuEdit, Children: () =>
        [
            new(Strings.MenuUndo, undo ?? vm.UndoCommand, "Ctrl+Z"),
            new(Strings.MenuRedo, redo ?? vm.RedoCommand, mac ? "Ctrl+Shift+Z" : "Ctrl+Y"),
            MenuEntry.Separator,
            new(Strings.MenuCommandBox, vm.CommandBox.ToggleCommand, "Ctrl+K"),
            new(Strings.MenuFind, editor?.OpenFindCommand, "Ctrl+F"),
            MenuEntry.Separator,
            new(Strings.NewLine, editor?.AddCueCommand, "Ctrl+Enter"),
            new(Strings.MenuSplit, editor?.SplitCueCommand, "Ctrl+B"),
            new(Strings.MenuMerge, editor?.MergeWithNextCommand, "Ctrl+M"),
            MenuEntry.Separator,
            new(Strings.MoveLineBack, editor?.NudgeBackCommand, "Alt+Left"),
            new(Strings.MoveLineForward, editor?.NudgeForwardCommand, "Alt+Right"),
            new(Strings.MenuSetStart, editor?.SetStartToPlayheadCommand),
            new(Strings.MenuSetEnd, editor?.SetEndToPlayheadCommand),
        ]);

        MenuEntry subtitle = new(Strings.MenuSubtitle, Children: () =>
        [
            new(Strings.MenuTranscribe, vm.TranscribeCommand, "Ctrl+T"),
            new(Strings.MenuCorrect, vm.CorrectCommand),
            new(Strings.MenuTranslate, vm.TranslateCommand),
            new(Strings.MenuRetry, vm.RetryFailedLinesCommand,
                Tip: Strings.MenuRetryTip),
            MenuEntry.Separator,
            new(Strings.MenuTracks, vm.ManageTracksCommand),
            new(Strings.MenuGlossary, vm.EditGlossaryCommand),
            new(Strings.MenuStyle, vm.ShowStyleCommand),
        ]);

        MenuEntry view = mac
            ? new(Strings.MenuView, Children: () => themes)
            : new(Strings.MenuSettings, Children: () => [new(Strings.MenuPreferences, vm.PreferencesCommand, "Ctrl+OemComma"), new(Strings.MenuTheme, Children: () => themes)]);

        MenuEntry help = new(Strings.MenuHelp, Children: () =>
        [
            new(Strings.MenuGuide, vm.OpenUserGuideCommand),
            new(Strings.MenuShortcuts, vm.OpenShortcutsCommand),
            MenuEntry.Separator,
            .. mac ? Array.Empty<MenuEntry>() : [new(Strings.MenuUpdates, vm.CheckForUpdatesCommand), MenuEntry.Separator],
            new(Strings.MenuDiagnostics, vm.CreateDiagnosticsCommand),
            new(Strings.MenuLogs, vm.OpenLogFolderCommand),
            new(Strings.MenuBug, vm.ReportIssueCommand),
            .. mac ? Array.Empty<MenuEntry>() : [MenuEntry.Separator, new(Strings.MenuAbout, vm.OpenAboutCommand)],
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
        menu.Items.Add(new NativeMenuItem(Strings.MacAbout));
        menu.Items.Add(new NativeMenuItem(Strings.MacUpdates));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new NativeMenuItem(Strings.PreferencesEllipsis) { Gesture = MacGesture("Ctrl+OemComma") });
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
