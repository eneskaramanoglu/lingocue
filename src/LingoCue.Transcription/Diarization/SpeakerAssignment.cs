using System.Globalization;
using LingoCue.Core.Subtitles;

namespace LingoCue.Transcription.Diarization;

/// <summary>Gives recognized words the speaker separation's labels, and finds where speakers talk at once.</summary>
public static class SpeakerAssignment
{
    /// <summary>Farthest a word may be from every speaker turn and still take the nearest one.</summary>
    private static readonly TimeSpan s_nearest = TimeSpan.FromSeconds(1);

    /// <summary>A project keeps the labels in the language they were written in.</summary>
    private static readonly CultureInfo[] s_labelLanguages = [CultureInfo.GetCultureInfo("tr"), CultureInfo.GetCultureInfo("en")];

    /// <summary>The label of the n-th speaker (1-based) to be heard; the user renames them in the editor.</summary>
    public static string Label(int number) => CoreStrings.SpeakerNumber.With(number);

    /// <summary>The number in an automatic label, in whichever language the app wrote it; null for a name.</summary>
    public static int? NumberOf(string label)
    {
        foreach (var language in s_labelLanguages)
        {
            var prefix = CoreStrings.ResourceManager.GetString(nameof(CoreStrings.SpeakerNumber), language)!.Replace("{0}", string.Empty, StringComparison.Ordinal);
            if (label.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(label.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return number;
            }
        }

        return null;
    }

    /// <summary>A pause this long between words starts a new phrase even without punctuation.</summary>
    private static readonly TimeSpan s_phrasePause = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Each phrase (words up to a sentence end or a pause of half a second) takes the speaker whose turns
    /// cover most of it, so a sentence is never split between two people: per word, turn edges cut
    /// "Ben ne yemek | isterdim biliyor musun?" in two. A phrase no turn covers takes the speaker nearest
    /// to its words within a second, else the one before it. Speakers are numbered in the order they are
    /// first heard.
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
        var result = new List<Word>(words.Count);
        int? previous = null;
        foreach (var phrase in Phrases(words))
        {
            var covered = new Dictionary<int, TimeSpan>();
            foreach (var word in phrase)
            {
                foreach (var turn in turns)
                {
                    var shared = new TimeRange(turn.Start, turn.End).OverlapWith(word.Start, word.End);
                    if (shared > TimeSpan.Zero)
                    {
                        covered[turn.Speaker] = covered.GetValueOrDefault(turn.Speaker) + shared;
                    }
                }
            }

            int? speaker = covered.Count > 0
                ? covered.OrderByDescending(p => p.Value).First().Key
                : phrase.Select(Nearest).FirstOrDefault(s => s is not null) ?? previous;
            previous = speaker ?? previous;
            result.AddRange(phrase.Select(w => speaker is { } s ? w with { Speaker = Label(numbers[s]) } : w));
        }

        return result;

        int? Nearest(Word word)
        {
            var middle = word.Start + ((word.End - word.Start) / 2);
            var nearest = turns.Select(t => (t.Speaker, Distance: middle < t.Start ? t.Start - middle : middle > t.End ? middle - t.End : TimeSpan.Zero))
                .OrderBy(p => p.Distance).First();
            return nearest.Distance <= s_nearest ? nearest.Speaker : null;
        }
    }

    /// <summary>Words grouped into phrases: a new one after a sentence end or a pause.</summary>
    internal static IEnumerable<List<Word>> Phrases(IReadOnlyList<Word> words)
    {
        var phrase = new List<Word>();
        foreach (var word in words)
        {
            if (phrase.Count > 0 && (EndsSentence(phrase[^1].Text) || word.Start - phrase[^1].End >= s_phrasePause))
            {
                yield return phrase;
                phrase = [];
            }

            phrase.Add(word);
        }

        if (phrase.Count > 0)
        {
            yield return phrase;
        }
    }

    private static bool EndsSentence(string text) => text.TrimEnd('"', '\'', '»', ')').EndsWith('.') || text.TrimEnd('"', '\'', '»', ')').EndsWith('?') ||
                                                     text.TrimEnd('"', '\'', '»', ')').EndsWith('!') || text.EndsWith('…');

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
}
