using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Projects;

/// <summary>
/// The beginning of a paid recognition that was stopped or failed. Going on sends, and pays for, only the rest.
/// Kept apart from <see cref="Project.AsrRuns"/>: whatever reads those takes them for the whole recording.
/// </summary>
public sealed record UnfinishedRun
{
    public required string Engine { get; init; }

    public required string Model { get; init; }

    /// <summary>Requested language (null = auto-detect).</summary>
    public string? Language { get; init; }

    public bool Diarized { get; init; }

    /// <summary>With <see cref="MediaBytes"/>: which recording this is. Its name may change, and a project can get another video.</summary>
    public TimeSpan MediaDuration { get; init; }

    public long? MediaBytes { get; init; }

    /// <summary>Everything before this is recognized.</summary>
    public TimeSpan FinishedUntil { get; init; }

    public int FinishedParts { get; init; }

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Time and money spent so far.</summary>
    public TimeSpan Elapsed { get; init; }

    public decimal? CostUsd { get; init; }

    public List<Word> Words { get; init; } = [];

    public TimeSpan Remaining => MediaDuration - FinishedUntil;

    public bool Matches(string engine, string model, string? language, bool diarized)
        => Engine == engine && Model == model && Diarized == diarized &&
           string.Equals(Language ?? "auto", language ?? "auto", StringComparison.OrdinalIgnoreCase);

    /// <summary>Projects store whole milliseconds, so the duration is compared that closely only.</summary>
    public bool IsOf(TimeSpan mediaDuration, long? mediaBytes)
        => MediaBytes == mediaBytes && Math.Abs((MediaDuration - mediaDuration).TotalMilliseconds) <= 1;
}
