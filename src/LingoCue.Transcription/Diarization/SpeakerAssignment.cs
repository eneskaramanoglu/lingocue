using LingoCue.Core.Subtitles;

namespace LingoCue.Transcription.Diarization;

/// <summary>Gives recognized words the speaker separation's labels, and finds where speakers talk at once.</summary>
public static class SpeakerAssignment
{
    /// <summary>Farthest a word may be from every speaker turn and still take the nearest one.</summary>
    private static readonly TimeSpan s_nearest = TimeSpan.FromSeconds(1);

    /// <summary>The label of the n-th speaker (1-based) to be heard; the user renames them in the editor.</summary>
    public static string Label(int number) => $"Konuşmacı {number}";

    /// <summary>
    /// Each word takes the speaker whose turns cover most of it (the nearest one within a second when no
    /// turn does, else the speaker before it). Speakers are numbered in the order they are first heard.
    /// A lone word whose neighbours agree on another speaker and which its own speaker covers less than
    /// half of takes theirs: the voice print is unreliable on a single short word.
    /// </summary>
    public static List<Word> Assign(IReadOnlyList<Word> words, IReadOnlyList<SpeakerTurn> turns)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(turns);
        if (turns.Count == 0)
        {
            return [.. words];
        }

        var numbers = turns.OrderBy(t => t.Start).Select(t => t.Speaker).Distinct()
            .Select((speaker, i) => (speaker, number: i + 1)).ToDictionary(p => p.speaker, p => p.number);
        var picks = new (int? Speaker, double Share)[words.Count];
        int? previous = null;
        for (var i = 0; i < words.Count; i++)
        {
            var pick = Pick(words[i], turns) ?? (previous, 0);
            picks[i] = pick;
            previous = pick.Speaker ?? previous;
        }

        for (var i = 1; i + 1 < words.Count; i++)
        {
            if (picks[i - 1].Speaker is { } around && picks[i + 1].Speaker == around && picks[i].Speaker != around && picks[i].Share < 0.5)
            {
                picks[i] = (around, picks[i].Share);
            }
        }

        return [.. words.Select((w, i) => picks[i].Speaker is { } s ? w with { Speaker = Label(numbers[s]) } : w)];
    }

    /// <summary>Stretches of at least <paramref name="minimum"/> where two different speakers' turns overlap, merged.</summary>
    public static List<TimeRange> Overlaps(IReadOnlyList<SpeakerTurn> turns, TimeSpan minimum)
    {
        ArgumentNullException.ThrowIfNull(turns);
        var sorted = turns.OrderBy(t => t.Start).ToList();
        var found = new List<TimeRange>();
        for (var i = 0; i < sorted.Count; i++)
        {
            for (var j = i + 1; j < sorted.Count && sorted[j].Start < sorted[i].End; j++)
            {
                if (sorted[j].Speaker == sorted[i].Speaker)
                {
                    continue;
                }

                var end = sorted[j].End < sorted[i].End ? sorted[j].End : sorted[i].End;
                found.Add(new TimeRange(sorted[j].Start, end));
            }
        }

        var merged = new List<TimeRange>();
        foreach (var range in found.OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = merged[^1] with { End = range.End > merged[^1].End ? range.End : merged[^1].End };
            }
            else
            {
                merged.Add(range);
            }
        }

        return [.. merged.Where(r => r.Duration >= minimum)];
    }

    private static (int? Speaker, double Share)? Pick(Word word, IReadOnlyList<SpeakerTurn> turns)
    {
        var length = word.End - word.Start;
        if (length > TimeSpan.Zero)
        {
            var best = turns.GroupBy(t => t.Speaker)
                .Select(g => (Speaker: g.Key, Covered: g.Aggregate(TimeSpan.Zero, (sum, t) => sum + new TimeRange(t.Start, t.End).OverlapWith(word.Start, word.End))))
                .OrderByDescending(p => p.Covered).First();
            if (best.Covered > TimeSpan.Zero)
            {
                return (best.Speaker, best.Covered / length);
            }
        }

        var middle = word.Start + (length / 2);
        var nearest = turns.Select(t => (t.Speaker, Distance: middle < t.Start ? t.Start - middle : middle > t.End ? middle - t.End : TimeSpan.Zero))
            .OrderBy(p => p.Distance).First();
        return nearest.Distance <= s_nearest ? (nearest.Speaker, nearest.Distance == TimeSpan.Zero ? 1 : 0) : null;
    }
}
