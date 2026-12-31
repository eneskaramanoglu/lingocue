using LingoCue.Core.Subtitles;

namespace LingoCue.Transcription;

/// <summary>A model an engine can run, e.g. <c>large-v3-q5_0</c> or <c>gemini-3.5-transcribe</c>.</summary>
/// <param name="Id">Stable id stored in projects and settings.</param>
/// <param name="SizeBytes">Download size for local models; null for cloud models.</param>
public sealed record TranscriptionModel(string Id, string DisplayName, string Description, long? SizeBytes = null);

/// <param name="MediaPath">Video or audio file; the engine extracts what it needs.</param>
/// <param name="Duration">Media duration (from ffprobe), used for chunking and progress.</param>
/// <param name="Language">BCP 47 spoken language (<c>tr</c>); null = auto-detect.</param>
/// <param name="BeamSearch">Decode with several candidates (more accurate, slower); engines without it ignore it.</param>
/// <param name="Hints">Names and terms to spell as given (from the glossary); engines without prompts ignore them.</param>
/// <param name="UseNeuralEngine">macOS: run Whisper's encoder on the Apple Neural Engine (downloads a ~1.2 GB Core ML encoder once).</param>
/// <param name="SpeakerCount">How many people speak, for local speaker separation (with <paramref name="Diarize"/>); cloud engines find it themselves.</param>
/// <param name="Beginning">What an earlier, unfinished run of the same recording already recognized; only the rest is sent.</param>
/// <param name="OnPart">Told after each finished part but the last, so a run that stops later is not paid for twice. Engines that work in one piece ignore both.</param>
public sealed record TranscriptionRequest(
    string MediaPath,
    TimeSpan Duration,
    string? Language,
    string ModelId,
    bool Diarize = false,
    bool BeamSearch = false,
    IReadOnlyList<string>? Hints = null,
    bool UseNeuralEngine = false,
    int? SpeakerCount = null,
    RecognizedPart? Beginning = null,
    IProgress<RecognizedPart>? OnPart = null);

/// <summary>The recognized beginning of a recording. Words are as the engine gave them; the whole is cleaned at the end.</summary>
/// <param name="Until">Where the rest starts.</param>
/// <param name="Parts">How many parts it took.</param>
/// <param name="Elapsed">Time spent so far, earlier runs included.</param>
/// <param name="CostUsd">Money spent so far, earlier runs included.</param>
public sealed record RecognizedPart(TimeSpan Until, int Parts, IReadOnlyList<Word> Words, TimeSpan Elapsed, decimal? CostUsd);

/// <param name="Words">The whole recording, also when only the rest of it was sent (<see cref="TranscriptionRequest.Beginning"/>).</param>
/// <param name="Elapsed">Time of this run alone.</param>
/// <param name="EstimatedCostUsd">Cost of this run alone.</param>
public sealed record TranscriptionResult(
    IReadOnlyList<Word> Words,
    string Engine,
    string Model,
    string? DetectedLanguage,
    TimeSpan Elapsed,
    string? Device = null,
    decimal? EstimatedCostUsd = null,
    IReadOnlyList<TimeRange>? Overlaps = null);

public enum TranscriptionStage
{
    Preparing,
    DownloadingModel,
    ExtractingAudio,
    Uploading,
    Recognizing,
    SeparatingSpeakers,
    Finishing,
}

/// <param name="Fraction">0..1 overall progress of the job.</param>
public sealed record TranscriptionProgress(TranscriptionStage Stage, double Fraction, string? Detail = null);

/// <summary>Whether an engine can run right now, and if not, what the user should do (Turkish, shown in the UI).</summary>
public sealed record EngineAvailability(bool IsAvailable, string? Problem = null, string? Remedy = null)
{
    public static EngineAvailability Ready { get; } = new(true);
}

public interface ITranscriptionEngine
{
    /// <summary>Stable id stored in projects (<c>whisper</c>, <c>gemini</c>).</summary>
    string Id { get; }

    string DisplayName { get; }

    bool IsCloud { get; }

    bool SupportsDiarization { get; }

    IReadOnlyList<TranscriptionModel> Models { get; }

    string DefaultModelId { get; }

    Task<EngineAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default);

    Task<TranscriptionResult> TranscribeAsync(
        TranscriptionRequest request, IProgress<TranscriptionProgress>? progress = null, CancellationToken cancellationToken = default);
}

public sealed class TranscriptionException : Exception
{
    public TranscriptionException()
    {
    }

    public TranscriptionException(string message)
        : base(message)
    {
    }

    public TranscriptionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>What the user can do about it (Turkish), when known.</summary>
    public string? Remedy { get; init; }
}

public static partial class WordTimeline
{
    /// <summary>Shifts chunk-relative word times by the chunk start.</summary>
    public static IEnumerable<Word> Offset(IEnumerable<Word> words, TimeSpan offset)
        => words.Select(w => w with { Start = w.Start + offset, End = w.End + offset });

    /// <summary>
    /// Cleans engine output: trims, drops empty tokens and non-speech annotations (<c>*gülüşmeler*</c>,
    /// <c>[Müzik çalıyor]</c>, <c>(alkış)</c>, ♪, laughter such as "Eheheh"), attaches stand-alone
    /// punctuation to the previous word, fixes inverted or overlapping times and sorts by start.
    /// </summary>
    public static List<Word> Normalize(IEnumerable<Word> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var result = new List<Word>();
        char? openAnnotation = null;
        foreach (var raw in words.OrderBy(w => w.Start))
        {
            var text = raw.Text.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            // Annotations may span several words: "[Müzik" "çalıyor]".
            if (openAnnotation is { } close)
            {
                if (text.TrimEnd('.', ',', '!', '?').EndsWith(close))
                {
                    openAnnotation = null;
                }

                continue;
            }

            if (AnnotationClose(text) is { } closing)
            {
                // A lone ♪ or * is a marker, not the start of a multi-word annotation.
                if (text.Length > 1 && !text.TrimEnd('.', ',', '!', '?').EndsWith(closing))
                {
                    openAnnotation = closing;
                }

                continue;
            }

            if (IsLaughter(text) || text.All(c => c is '♪' or '♫' or '…' or '.' || char.IsWhiteSpace(c)))
            {
                continue;
            }

            var word = raw with
            {
                Text = text,
                End = raw.End < raw.Start ? raw.Start : raw.End,
            };

            if (result.Count > 0 && IsPunctuationOnly(text))
            {
                var previous = result[^1];
                result[^1] = previous with { Text = previous.Text + text, End = word.End > previous.End ? word.End : previous.End };
                continue;
            }

            if (result.Count > 0 && word.Start < result[^1].End)
            {
                // Overlap from engine rounding: trust the later word's start.
                result[^1] = result[^1] with { End = word.Start };
            }

            result.Add(word);
        }

        return result;
    }

    private static bool IsPunctuationOnly(string text) => text.All(c => char.IsPunctuation(c) || char.IsSymbol(c));

    /// <summary>The closing character when the word opens a bracketed/starred annotation.</summary>
    private static char? AnnotationClose(string text) => text[0] switch
    {
        '[' => ']',
        '(' => ')',
        '*' => '*',
        '♪' => '♪',
        _ => null,
    };

    // "Eheheh", "hahaha", "hehe", "Hıhıhı": at least two h+vowel pairs, nothing else.
    internal static bool IsLaughter(string text)
        => LaughterPattern().IsMatch(text.Trim('.', ',', '!', '?', '…'));

    [System.Text.RegularExpressions.GeneratedRegex("^[aeıiAEIİ]?(?:[hH][aeıiAEIİ]){2,}[hH]?$")]
    private static partial System.Text.RegularExpressions.Regex LaughterPattern();
}
