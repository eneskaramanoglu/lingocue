using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LingoCue.App.ViewModels;

/// <summary>One speaker of the track in the rename list: the current name, how many lines, and the new name.</summary>
public sealed partial class SpeakerNameRow(string original, int count) : ObservableObject
{
    public string Original { get; } = original;

    public int Count { get; } = count;

    public string CountText => Strings.LineCount.With(Count);

    [ObservableProperty]
    public partial string Name { get; set; } = original;
}

public sealed partial class SubtitleEditorViewModel
{
    /// <summary>The track's speakers, in the order they first speak (filled when the rename list opens).</summary>
    public ObservableCollection<SpeakerNameRow> SpeakerNames { get; } = [];

    public bool HasSpeakers => Cues.Any(c => c.HasSpeaker);

    [RelayCommand]
    private void LoadSpeakerNames()
    {
        SpeakerNames.Clear();
        foreach (var group in Cues.Where(c => c.HasSpeaker).GroupBy(c => c.Speaker!, StringComparer.Ordinal))
        {
            SpeakerNames.Add(new SpeakerNameRow(group.Key, group.Count()));
        }
    }

    /// <summary>Renames every line of each changed speaker ("Konuşmacı 1" → "Enes") as one undo step.</summary>
    [RelayCommand]
    private void ApplySpeakerNames()
    {
        var renames = SpeakerNames
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && r.Name.Trim() != r.Original)
            .ToDictionary(r => r.Original, r => r.Name.Trim(), StringComparer.Ordinal);
        if (renames.Count == 0)
        {
            return;
        }

        WithEditKey(UniqueKey("speakers"), () =>
        {
            foreach (var row in Cues)
            {
                if (row.Speaker is { } speaker && renames.TryGetValue(speaker, out var name))
                {
                    row.Speaker = name;
                }
            }
        });
        LoadSpeakerNames();
    }
}
