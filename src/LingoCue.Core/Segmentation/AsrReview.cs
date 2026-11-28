using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Segmentation;

/// <summary>Ties speech recognition to the project: glossary spelling hints in, doubtful lines flagged out.</summary>
public static class AsrReview
{
    /// <summary>
    /// A word below this confidence marks its line for review. Whisper's token probabilities sit
    /// around 0.8–1.0 for clear speech; a hallucinated segment gets 0.
    /// </summary>
    public const double DoubtfulConfidence = 0.25;

    /// <summary>Source-language glossary terms as the recognizer should spell them (target-language entries are left out).</summary>
    public static IReadOnlyList<string> SpellingHints(IEnumerable<GlossaryEntry> glossary)
    {
        ArgumentNullException.ThrowIfNull(glossary);
        return [.. glossary
            .Where(e => string.IsNullOrWhiteSpace(e.TargetLanguage))
            .OrderBy(e => e.Suggested) // confirmed entries first: the hint list is capped
            .Select(e => e.Effective.Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Shortest stretch of two people talking at once that marks a line for review.</summary>
    public static readonly TimeSpan MinOverlap = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Marks lines where two or more speakers talk at once: speech recognition writes one voice there and
    /// may skip or mix the other. Returns how many lines were newly marked.
    /// </summary>
    public static int FlagOverlaps(IEnumerable<Cue> cues, IReadOnlyList<TimeRange> overlaps)
    {
        ArgumentNullException.ThrowIfNull(cues);
        ArgumentNullException.ThrowIfNull(overlaps);
        var flagged = 0;
        foreach (var cue in cues)
        {
            var shared = overlaps.Aggregate(TimeSpan.Zero, (sum, o) => sum + o.OverlapWith(cue.Start, cue.End));
            if (shared >= MinOverlap && !cue.Marks.HasFlag(CueMarks.NeedsReview))
            {
                cue.Marks |= CueMarks.NeedsReview;
                flagged++;
            }
        }

        return flagged;
    }

    /// <summary>Marks lines holding a doubtful word for review; returns how many were marked.</summary>
    public static int FlagDoubtful(IEnumerable<Cue> cues)
    {
        ArgumentNullException.ThrowIfNull(cues);
        var flagged = 0;
        foreach (var cue in cues)
        {
            if (cue.Words.Any(w => w.Confidence < DoubtfulConfidence))
            {
                cue.Marks |= CueMarks.NeedsReview;
                flagged++;
            }
        }

        return flagged;
    }
}
