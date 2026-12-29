using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LingoCue.Core.Text;

namespace LingoCue.App.ViewModels;

/// <summary>Something the command box can do: run a command, open a setting, a track, a file or a line.</summary>
/// <param name="Group">Shown on the right ("Komut", "Stil", "Satır 7").</param>
/// <param name="CanRun">Null = always; an entry that cannot run now is shown greyed out, so it is not taken for missing.</param>
public sealed record CommandBoxItem(string Title, string Group, Action Run, string? Keywords = null, string? Shortcut = null, Func<bool>? CanRun = null);

public sealed record CommandBoxRow(CommandBoxItem Item, bool IsEnabled)
{
    public string Title => Item.Title;

    public string Group => Item.Group;

    public string? Shortcut => Item.Shortcut;
}

/// <summary>
/// "Ara ya da komut" (Ctrl+K / ⌘K): one box that finds commands, style settings, tracks, recent files and
/// subtitle lines. The entries are asked for when the box opens, so they always match the open project.
/// </summary>
/// <param name="entries">Everything except the lines, in the order an empty box lists them.</param>
/// <param name="lines">Subtitle lines for a query, in track order.</param>
public sealed partial class CommandBoxViewModel(Func<IEnumerable<CommandBoxItem>> entries, Func<string, IEnumerable<CommandBoxItem>> lines) : ViewModelBase
{
    internal const int MaxRows = 9;

    /// <summary>Rows kept for subtitle lines when there are more matches than fit.</summary>
    internal const int LineRows = 4;

    private const int MinLineQuery = 2;

    private List<CommandBoxItem> _entries = [];

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    public ObservableCollection<CommandBoxRow> Rows { get; } = [];

    [ObservableProperty]
    public partial CommandBoxRow? SelectedRow { get; set; }

    [ObservableProperty]
    public partial bool HasNoResults { get; private set; }

    [RelayCommand]
    private void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        _entries = [.. entries()];
        Query = string.Empty;
        Refresh();
        IsOpen = true;
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    partial void OnQueryChanged(string value) => Refresh();

    private void Refresh()
    {
        var query = Query.Trim();
        // The sort is stable: entries that fit equally well keep their order.
        var found = _entries
            .Select(e => (Entry: e, Score: QuickSearch.Score(query, e.Title, e.Keywords), Enabled: e.CanRun?.Invoke() != false))
            .Where(x => x.Score is not null && (query.Length > 0 || x.Enabled))
            .OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.Score)
            .Select(x => new CommandBoxRow(x.Entry, x.Enabled))
            .ToList();
        var texts = query.Length < MinLineQuery ? [] : lines(query).Take(MaxRows).Select(l => new CommandBoxRow(l, true)).ToList();
        var forEntries = Math.Min(found.Count, MaxRows - Math.Min(texts.Count, LineRows));

        Rows.Clear();
        foreach (var row in found.Take(forEntries).Concat(texts.Take(MaxRows - forEntries)))
        {
            Rows.Add(row);
        }

        SelectedRow = Rows.FirstOrDefault();
        HasNoResults = Rows.Count == 0;
    }

    /// <summary>Arrow keys; goes round at both ends.</summary>
    public void MoveSelection(int by)
    {
        if (Rows.Count > 0)
        {
            var at = SelectedRow is { } row ? Rows.IndexOf(row) : 0;
            SelectedRow = Rows[(((at + by) % Rows.Count) + Rows.Count) % Rows.Count];
        }
    }

    /// <summary>Runs a row (Enter or a click) and closes the box; a greyed-out one does nothing.</summary>
    public void Run(CommandBoxRow? row)
    {
        if (row is { IsEnabled: true })
        {
            Close();
            row.Item.Run();
        }
    }
}
