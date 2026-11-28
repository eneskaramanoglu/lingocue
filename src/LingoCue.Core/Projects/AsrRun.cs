using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Projects;

/// <summary>
/// Cached speech-recognition output stored in the project, so re-segmenting or re-creating a track
/// never pays for (or waits on) recognition again.
/// </summary>
public sealed record AsrRun
{
    public required string Engine { get; init; }

    public required string Model { get; init; }

    /// <summary>Requested language (null = auto-detect).</summary>
    public string? Language { get; init; }

    public string? DetectedLanguage { get; init; }

    public bool Diarized { get; init; }

    /// <summary>How many speakers the run was told to separate (local diarization only; null otherwise).</summary>
    public int? SpeakerCount { get; init; }

    /// <summary>Stretches where two or more speakers talk at once (local diarization only).</summary>
    public List<TimeRange> Overlaps { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public TimeSpan Elapsed { get; init; }

    public decimal? CostUsd { get; init; }

    public List<Word> Words { get; init; } = [];

    public bool Matches(string engine, string model, string? language, bool diarized, int? speakerCount = null)
        => Engine == engine && Model == model && Diarized == diarized && (!diarized || SpeakerCount == speakerCount) &&
           string.Equals(Language ?? "auto", language ?? "auto", StringComparison.OrdinalIgnoreCase);
}
