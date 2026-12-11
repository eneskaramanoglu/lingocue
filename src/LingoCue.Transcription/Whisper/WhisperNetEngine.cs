using System.Diagnostics;
using LingoCue.Core.Platform;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Text;
using LingoCue.Media.Audio;
using LingoCue.Transcription.Diarization;
using LingoCue.Transcription.Models;
using Microsoft.Extensions.Logging;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

namespace LingoCue.Transcription.Whisper;

/// <summary>
/// Local transcription with whisper.cpp through Whisper.net. GPU runtime order: CUDA → Vulkan → CPU
/// on Windows, CoreML → CPU on macOS; both macOS runtimes run on the GPU through Metal (the
/// Whisper.net.Runtime.Metal package ships the shader) and the CoreML one falls back to Metal
/// without its encoder model. The device actually used is read from whisper.cpp's log. Models are
/// downloaded on first use.
/// </summary>
public sealed partial class WhisperNetEngine : ITranscriptionEngine, IDisposable
{
    private static readonly TimeSpan s_vadPadding = TimeSpan.FromMilliseconds(300);

    /// <summary>Speech regions closer than this are decoded together, with their real pause.</summary>
    private static readonly TimeSpan s_mergeGap = TimeSpan.FromSeconds(1);

    /// <summary>Pause left between regions that were further apart, so Whisper still hears a break.</summary>
    private static readonly TimeSpan s_joinGap = TimeSpan.FromMilliseconds(600);

    /// <summary>Shortest stretch of two speakers at once worth reporting (shorter ones are mostly cross-fades).</summary>
    private static readonly TimeSpan s_minOverlap = TimeSpan.FromMilliseconds(200);

    /// <summary>Silence before each chunk: Whisper (with beam search) skipped speech that began right at a window's start.</summary>
    private static readonly TimeSpan s_leadIn = TimeSpan.FromMilliseconds(500);

    /// <summary>How far a word may start before the previous chunk's last word ended and still be kept.</summary>
    private static readonly TimeSpan s_repeatTolerance = TimeSpan.FromMilliseconds(100);

    /// <summary>Most packed audio decoded in one call: a little under Whisper's 30-second window.</summary>
    private static readonly TimeSpan s_chunkLength = TimeSpan.FromSeconds(28);

    /// <summary>Audio Whisper hears when detecting a region's language (its model looks at one 30-second window).</summary>
    private static readonly TimeSpan s_detectWindow = TimeSpan.FromSeconds(30);

    private readonly IAudioExtractor _audio;
    private readonly ModelDownloader _downloader;
    private readonly IPlatformInfo _platform;
    private readonly ILogger<WhisperNetEngine> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WhisperFactory? _factory;
    private string? _factoryModel;

    public WhisperNetEngine(IAudioExtractor audio, ModelDownloader downloader, IPlatformInfo platform, ILogger<WhisperNetEngine> logger)
    {
        _audio = audio;
        _downloader = downloader;
        _platform = platform;
        _logger = logger;
        RuntimeOptions.RuntimeLibraryOrder = platform.Platform == OsPlatform.MacOS
            ? [RuntimeLibrary.CoreML, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx]
            : [RuntimeLibrary.Cuda, RuntimeLibrary.Cuda12, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
    }

    public string Id => "whisper";

    public string DisplayName => "Whisper (yerel)";

    public bool IsCloud => false;

    public bool SupportsDiarization => true;

    public IReadOnlyList<TranscriptionModel> Models => WhisperModels.All;

    public string DefaultModelId => WhisperModels.LargeV3Q5;

    public string ModelDirectory => Path.Combine(_platform.AppDataDirectory, "models");

    public bool IsModelDownloaded(string modelId) => ModelDownloader.IsDownloaded(ModelDirectory, WhisperModels.FileFor(modelId));

    public Task<EngineAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(EngineAvailability.Ready); // CPU always works; the device is reported after loading

    public async Task<TranscriptionResult> TranscribeAsync(
        TranscriptionRequest request, IProgress<TranscriptionProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var stopwatch = Stopwatch.StartNew();
        await _gate.WaitAsync(cancellationToken); // one native model in memory at a time
        var wav = Path.Combine(Path.GetTempPath(), "LingoCue", $"asr-{Guid.NewGuid():N}.wav");
        try
        {
            progress?.Report(new(TranscriptionStage.Preparing, 0));

            var modelFile = WhisperModels.FileFor(request.ModelId);
            var modelPath = await _downloader.EnsureAsync(ModelDirectory, modelFile,
                Scale(progress, TranscriptionStage.DownloadingModel, 0, 0.2, modelFile.FileName), cancellationToken);
            var vadPath = await _downloader.EnsureAsync(ModelDirectory, WhisperModels.SileroVad, cancellationToken: cancellationToken);
            if (_platform.Platform == OsPlatform.MacOS)
            {
                // whisper.cpp uses the Core ML encoder when its folder sits next to the model, Metal otherwise.
                if (request.UseNeuralEngine)
                {
                    await CoreMlEncoder.EnsureAsync(ModelDirectory, request.ModelId, _downloader,
                        Scale(progress, TranscriptionStage.DownloadingModel, 0, 0.2, "Neural Engine kodlayıcısı (~1,2 GB, bir kez)"), cancellationToken);
                }
                else
                {
                    CoreMlEncoder.SetEnabled(ModelDirectory, request.ModelId, enabled: false);
                }
            }

            await _audio.ExtractAsync(request.MediaPath, wav, AudioOutputFormat.Wav16kMonoLeveled, totalForProgress: request.Duration,
                progress: new Progress<double>(f => progress?.Report(new(TranscriptionStage.ExtractingAudio, 0.2 + (f * 0.1)))),
                cancellationToken: cancellationToken);

            var speech = await DetectSpeechAsync(vadPath, wav, cancellationToken);
            // Core ML compiles the encoder for this Mac on its first use; that can take minutes.
            progress?.Report(new(TranscriptionStage.Recognizing, 0.32,
                request.UseNeuralEngine && _platform.Platform == OsPlatform.MacOS ? "Neural Engine hazırlanıyor (ilk seferde birkaç dakika sürebilir)" : null));

            // whisper.cpp picks its backend while the model and state load; its log says which one.
            var nativeLog = new List<string>();
            using var logSubscription = LogProvider.AddLogger((level, message) =>
            {
                if (message is null)
                {
                    return;
                }

                lock (nativeLog)
                {
                    nativeLog.Add(message);
                }

                // With the Neural Engine off the encoder folder is renamed on purpose, so the CoreML
                // runtime's "failed to load Core ML model" is expected and only misleads in the log.
                var expected = !request.UseNeuralEngine && message.Contains("failed to load Core ML model", StringComparison.Ordinal);
                if (level is WhisperLogLevel.Error or WhisperLogLevel.Warning && !expected)
                {
                    LogNative(level.ToString(), message.TrimEnd());
                }
            });

            var factory = GetFactory(modelPath, request.ModelId);
            var (samples, sampleRate) = WavSamples.Read(wav);
            var total = request.Duration > TimeSpan.Zero ? request.Duration : TimeSpan.FromSeconds(samples.Length / (double)sampleRate);
            var job = new DecodeJob(factory, request, samples, sampleRate, total, speech, nativeLog, progress, cancellationToken);

            // Speaker separation runs on the CPU while Whisper decodes on the GPU; it is awaited at the end.
            using var diarizeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var decoding = true;
            Task<IReadOnlyList<SpeakerTurn>>? diarizing = null;
            if (request is { Diarize: true, SpeakerCount: { } speakers })
            {
                var segmentation = await _downloader.EnsureAsync(ModelDirectory, DiarizationModels.Segmentation, cancellationToken: cancellationToken);
                var embedding = await _downloader.EnsureAsync(ModelDirectory, DiarizationModels.Embedding, cancellationToken: cancellationToken);
                var separation = new Progress<double>(f =>
                {
                    if (!Volatile.Read(ref decoding))
                    {
                        progress?.Report(new(TranscriptionStage.SeparatingSpeakers, 0.98, $"%{f * 100:0}"));
                    }
                });
                diarizing = SpeakerDiarizer.RunAsync(segmentation, embedding, samples, speakers, separation, diarizeCts.Token);
            }

            // A mixed-language recording: each speech region is detected among the chosen languages, then
            // every language is decoded in its own pass over just its regions.
            var mixed = LanguageSelection.Mixed(request.Language);
            IReadOnlyList<(string Language, IReadOnlyList<SpeechRegion> Regions)> passes;
            if (mixed.Count > 1 && speech.Count > 0)
            {
                passes = await DetectLanguagesAsync(job, mixed);
            }
            else
            {
                passes = [(ToWhisperLanguage(LanguageSelection.Main(request.Language) ?? request.Language), speech)];
            }

            var words = new List<Word>();
            string? detected = null;
            var decodeStart = job.Fraction;
            var totalRegions = Math.Max(1, passes.Sum(p => p.Regions.Count));
            var done = 0;
            foreach (var (language, regions) in passes)
            {
                var share = (0.98 - decodeStart) * Math.Max(1, regions.Count) / totalRegions;
                var result = await DecodeAsync(job, language, regions, tag: mixed.Count > 1, decodeStart + (done * (0.98 - decodeStart) / totalRegions), share);
                done += regions.Count;
                detected ??= result.Detected;
                words.AddRange(result.Words);
            }

            var usedDevice = ResolveDevice(job, null);
            var normalized = WordTimeline.Normalize(words);
            List<TimeRange>? overlaps = null;
            if (diarizing is not null)
            {
                Volatile.Write(ref decoding, false);
                progress?.Report(new(TranscriptionStage.SeparatingSpeakers, 0.98));
                var turns = await diarizing;
                normalized = SpeakerAssignment.Assign(normalized, turns);
                overlaps = SpeakerAssignment.Overlaps(turns, s_minOverlap);
                var speakerCount = turns.Select(t => t.Speaker).Distinct().Count();
                LogSpeakers(speakerCount, turns.Count, overlaps.Count);
            }

            progress?.Report(new(TranscriptionStage.Finishing, 1, usedDevice));
            LogFinished(normalized.Count, job.Dropped, job.Suspicious, stopwatch.Elapsed);
            var reported = mixed.Count > 1 ? (words.Any(w => w.Language == mixed[0]) ? mixed[0] : AsrTracksLanguage(words) ?? mixed[0]) : detected;
            return new TranscriptionResult(normalized, Id, request.ModelId, reported, stopwatch.Elapsed, usedDevice, 0m, overlaps);
        }
        catch (Exception ex) when (WhisperLoadFailure(ex))
        {
            throw new TranscriptionException($"Whisper could not run: {ex.Message}", ex)
            {
                Remedy = "Model yüklenemedi. GPU belleği yetmiyor olabilir: daha küçük 'large-v3-turbo' modelini deneyin. " +
                         "Sorun sürerse ekran kartı sürücünüzü güncelleyin.",
            };
        }
        finally
        {
            TryDelete(wav);
            _gate.Release();
        }
    }

    /// <summary>The detection pass: one language per speech region, smoothed, grouped by language.</summary>
    private async Task<IReadOnlyList<(string Language, IReadOnlyList<SpeechRegion> Regions)>> DetectLanguagesAsync(DecodeJob job, IReadOnlyList<string> candidates)
    {
        var detectStopwatch = Stopwatch.StartNew();
        // A small model detects each region; the recognition model checks only the regions it is unsure of.
        var smallPath = await _downloader.EnsureAsync(ModelDirectory, WhisperModels.LanguageDetector, cancellationToken: job.Token);
        using var smallFactory = WhisperFactory.FromPath(smallPath);
        await using var small = smallFactory.CreateBuilder().WithLanguage("auto").Build();
        WhisperProcessor? large = null;
        var regions = job.Speech;
        var detectedRegions = new List<DetectedRegion>(regions.Count);
        var candidateArray = candidates.ToArray();
        var checkedByLarge = 0;
        try
        {
            for (var i = 0; i < regions.Count; i++)
            {
                job.Token.ThrowIfCancellationRequested();
                var region = regions[i];
                var slice = Slice(job.Samples, job.SampleRate, region.Start - s_vadPadding, region.End + s_vadPadding, s_detectWindow);
                var guess = await Task.Run(() => small.DetectLanguageWithProbability(slice, candidateArray), job.Token);
                if (guess.probability < LanguageRuns.SureProbability)
                {
                    large ??= job.Factory.CreateBuilder().WithLanguage("auto").Build();
                    var processor = large;
                    guess = await Task.Run(() => processor.DetectLanguageWithProbability(slice, candidateArray), job.Token);
                    checkedByLarge++;
                }

                var language = LanguageCodes.Primary(guess.language);
                detectedRegions.Add(new DetectedRegion(region, candidates.Contains(language) ? language : candidates[0], candidates.Contains(language) ? guess.probability : 0));
                LogRegion(region.Start, region.End, language, guess.probability);
                job.Report(0.32 + (0.1 * (i + 1) / regions.Count), $"Dil algılanıyor ({i + 1}/{regions.Count})");
            }
        }
        finally
        {
            if (large is not null)
            {
                await large.DisposeAsync();
            }
        }

        var languages = LanguageRuns.Smooth(detectedRegions, candidates[0]);
        var passes = LanguageRuns.Group(regions, languages);
        job.Candidates = candidates;
        job.Fraction = 0.42;
        var summary = string.Join(", ", passes.Select(p => $"{p.Language}: {p.Regions.Count}"));
        LogDetected(regions.Count, summary, checkedByLarge, detectStopwatch.Elapsed);
        return passes;
    }

    private async Task<(List<Word> Words, string? Detected)> DecodeAsync(
        DecodeJob job, string language, IReadOnlyList<SpeechRegion> regions, bool tag, double from, double share)
    {
        var request = job.Request;
        var builder = job.Factory.CreateBuilder()
            .WithLanguage(language)
            .WithTokenTimestamps()
            .WithProbabilities();
        if (PromptFor(language, request.Hints) is { } prompt)
        {
            builder = builder.WithPrompt(prompt);
            if (request.Hints is { Count: > 0 })
            {
                // Keep the names in front of every 30-second window, not only the first one.
                builder = builder.WithCarryInitialPrompt(true);
            }
        }

        if (request.BeamSearch)
        {
            builder = builder.WithBeamSearchSamplingStrategy(b => b.WithBeamSize(BeamSize));
        }

        // Only the speech regions are decoded (see SpeechTimeline), in chunks that fit one Whisper window;
        // times are mapped back afterwards. In one long pass Whisper sometimes ends a 30-second window
        // early and skips the rest of it: on a four-person table talk half of the speech was lost that way.
        // No speech regions (VAD hears none under music, e.g. a song): the whole recording, still in chunks.
        IReadOnlyList<SpeechRegion> decoded = regions.Count > 0 ? regions : [new SpeechRegion(TimeSpan.Zero, job.Total)];
        var chunks = SpeechTimeline.Chunk(decoded, job.Total, s_vadPadding, s_mergeGap, s_joinGap, s_chunkLength, s_leadIn);
        var originalLength = TimeSpan.FromSeconds(job.Samples.Length / (double)job.SampleRate);
        var packedLength = TimeSpan.FromSeconds(chunks.Sum(c => c.PackedDuration.TotalSeconds));
        var pieceCount = chunks.Sum(c => c.Pieces.Count);
        LogPacked(originalLength, packedLength, pieceCount, chunks.Count);

        // The progress handler is fixed when the processor is built, so it reads the current chunk's share.
        var chunkFrom = from;
        var chunkShare = share;
        builder = builder.WithProgressHandler(p => job.Report(chunkFrom + (p / 100.0 * chunkShare), ResolveDevice(job, language)));
        await using var processor = builder.Build();

        var words = new List<Word>();
        string? detected = null;
        string? previous = null;
        IReadOnlyList<SpeechTimeline?> passes = chunks.Count > 0 ? [.. chunks] : [null];
        var totalPacked = Math.Max(1e-6, chunks.Sum(c => c.PackedDuration.TotalSeconds));
        var donePacked = 0.0;
        // Neighbouring chunks share their padding; a word heard again at the start of the next chunk is skipped.
        TimeSpan? previousChunkEnd = null;
        foreach (var timeline in passes)
        {
            var chunkStartIndex = words.Count;
            var input = timeline?.Pack(job.Samples, job.SampleRate) ?? job.Samples;
            var part = timeline is null ? 1 : timeline.PackedDuration.TotalSeconds / totalPacked;
            chunkFrom = from + (donePacked * share);
            chunkShare = part * share;
            donePacked += part;
            await foreach (var segment in processor.ProcessAsync(input, job.Token))
            {
                detected ??= segment.Language;
                // Packed audio holds only speech pieces, so a segment is checked against them in packed time;
                // mapped back, a segment that starts in a join gap would seem to cover all the cut silence.
                var speech = timeline is null
                    ? WhisperTokenWords.OverlapsSpeech(segment.Start, segment.End, job.Speech, s_vadPadding)
                    : timeline.SpeechShare(segment.Start, segment.End) >= WhisperTokenWords.MinSpeechShare;
                if (!speech)
                {
                    job.Dropped++;
                    continue;
                }

                var text = segment.Text ?? string.Empty;
                var tokens = segment.Tokens.Select(t => new RawToken(t.Text ?? string.Empty, t.Start, t.End, t.Probability, t.DtwTimestamp));
                var segmentWords = WhisperTokenWords.RepairText(WhisperTokenWords.ToWords(tokens), text);
                var doubtful = WhisperHallucinations.IsSuspicious(text, previous, segment.NoSpeechProbability, segment.Probability) ||
                               (tag && WrittenInAnotherLanguage(text, language, job.Candidates));
                job.Suspicious += doubtful ? 1 : 0;
                previous = segment.Text;
                foreach (var word in segmentWords)
                {
                    var mapped = timeline is null ? word : word with { Start = timeline.ToSource(word.Start), End = timeline.ToSource(word.End) };
                    mapped = tag ? mapped with { Language = language } : mapped;
                    if (previousChunkEnd is { } chunkEnd && mapped.Start < chunkEnd - s_repeatTolerance)
                    {
                        continue;
                    }

                    words.Add(doubtful ? mapped with { Confidence = 0 } : mapped);
                }
            }

            if (words.Count > chunkStartIndex)
            {
                previousChunkEnd = words[^1].End;
            }
        }

        return (words, detected);
    }

    /// <summary>
    /// The device whisper.cpp decodes on. whisper.cpp creates its state, and logs the backend ("using MTL0
    /// backend", "Core ML model loaded"), only when decoding starts, not in Build(), so the device is named
    /// on the first progress report of the recognition model instead of falling back to the runtime name.
    /// </summary>
    private string ResolveDevice(DecodeJob job, string? language)
    {
        lock (job)
        {
            if (!job.DeviceResolved)
            {
                job.Device = DescribeDevice(job.NativeLog);
                job.DeviceResolved = true;
                LogStarting(job.Request.ModelId, job.Device, language ?? "?");
            }

            return job.Device;
        }
    }

    /// <summary>
    /// A stretch decoded as one language whose text reads as another chosen language: the detection was
    /// probably wrong (Whisper then translates or garbles it), so a person should look at it.
    /// </summary>
    internal static bool WrittenInAnotherLanguage(string text, string language, IReadOnlyList<string> candidates)
        => candidates.Count > 1 && TextLanguageGuess.Guess(text, candidates) is { } guess && guess != language;

    /// <summary>The language with the most words in a mixed result.</summary>
    private static string? AsrTracksLanguage(List<Word> words)
        => words.Where(w => w.Language is not null).GroupBy(w => w.Language!).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

    /// <summary>Samples between two times, at most <paramref name="max"/> long (Whisper detects on one 30-second window).</summary>
    private static float[] Slice(float[] samples, int sampleRate, TimeSpan from, TimeSpan to, TimeSpan max)
    {
        var start = Math.Clamp((int)(Math.Max(0, from.TotalSeconds) * sampleRate), 0, samples.Length);
        var end = Math.Clamp((int)(to.TotalSeconds * sampleRate), start, samples.Length);
        end = Math.Min(end, start + (int)(max.TotalSeconds * sampleRate));
        return samples[start..end];
    }

    /// <summary>Shared state of one transcription while its passes run.</summary>
    private sealed class DecodeJob(
        WhisperFactory factory, TranscriptionRequest request, float[] samples, int sampleRate, TimeSpan total,
        IReadOnlyList<SpeechRegion> speech, List<string> nativeLog, IProgress<TranscriptionProgress>? progress, CancellationToken token)
    {
        public WhisperFactory Factory { get; } = factory;

        public TranscriptionRequest Request { get; } = request;

        public float[] Samples { get; } = samples;

        public int SampleRate { get; } = sampleRate;

        public TimeSpan Total { get; } = total;

        /// <summary>All speech regions of the recording (segments outside them are dropped).</summary>
        public IReadOnlyList<SpeechRegion> Speech { get; } = speech;

        public List<string> NativeLog { get; } = nativeLog;

        public CancellationToken Token { get; } = token;

        public IReadOnlyList<string> Candidates { get; set; } = [];

        public string Device { get; set; } = "?";

        /// <summary>The device was read from whisper.cpp's log after decoding started.</summary>
        public bool DeviceResolved { get; set; }

        /// <summary>Progress reached before decoding starts.</summary>
        public double Fraction { get; set; } = 0.32;

        public int Dropped { get; set; }

        public int Suspicious { get; set; }

        public void Report(double fraction, string? detail) => progress?.Report(new(TranscriptionStage.Recognizing, fraction, detail ?? Device));
    }

    public void Dispose()
    {
        _factory?.Dispose();
        _gate.Dispose();
    }

    /// <summary>
    /// Whisper continues the style of its prompt. A short, punctuated Turkish sentence nudges it toward
    /// punctuated output with Turkish characters instead of a bare word stream.
    /// </summary>
    internal static string? PromptFor(string whisperLanguage, IReadOnlyList<string>? hints = null)
    {
        var style = whisperLanguage switch
        {
            "tr" => "Merhaba, hoş geldiniz. Bugün neler yapacağız? Evet, başlayalım.",
            "en" => "Hello, welcome. What are we doing today? Yes, let's begin.",
            "ko" => "안녕하세요, 반갑습니다. 오늘은 무엇을 할까요? 네, 시작하겠습니다.",
            _ => null,
        };

        // Names from the glossary, spelled the way they should come out. Whisper reads at most 224
        // prompt tokens (and the carried prompt takes room from the context), so the list is capped.
        var names = new List<string>();
        var length = 0;
        foreach (var hint in hints ?? [])
        {
            var name = hint.Trim();
            if (name.Length == 0 || name.Length > 40 || names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (length + name.Length + 2 > MaxHintCharacters)
            {
                break;
            }

            names.Add(name);
            length += name.Length + 2;
        }

        if (names.Count == 0)
        {
            return style;
        }

        var list = string.Join(", ", names) + ".";
        return style is null ? list : $"{style} {list}";
    }

    /// <summary>Beam width used by the "En iyi" accuracy mode (the value OpenAI's Whisper uses).</summary>
    internal const int BeamSize = 5;

    /// <summary>Room for glossary names in the prompt (about 60 tokens of Turkish text).</summary>
    internal const int MaxHintCharacters = 180;

    internal static string ToWhisperLanguage(string? language)
        => string.IsNullOrWhiteSpace(language) || language.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? "auto"
            : language.Split('-', '_')[0].ToLowerInvariant();

    private static async Task<IReadOnlyList<SpeechRegion>> DetectSpeechAsync(string vadPath, string wav, CancellationToken cancellationToken)
    {
        using var vadFactory = WhisperVadFactory.FromPath(vadPath);
        using var vad = vadFactory.CreateBuilder().WithThreshold(0.5f).Build();
        await using var stream = File.OpenRead(wav);
        var segments = await vad.DetectSpeechAsync(stream, cancellationToken);
        return [.. segments.Select(s => new SpeechRegion(s.Start, s.End))];
    }

    private WhisperFactory GetFactory(string modelPath, string modelId)
    {
        if (_factory is not null && _factoryModel == modelId)
        {
            return _factory;
        }

        _factory?.Dispose();
        // DTW aligns every token against the audio; whisper's default token times collapse to
        // segment edges in fast, overlapping speech (docs/reports/asr-comparison.md).
        _factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions
        {
            UseDtwTimeStamps = true,
            HeadsPreset = modelId == WhisperModels.LargeV3TurboQ5 ? WhisperAlignmentHeadsPreset.LargeV3Turbo : WhisperAlignmentHeadsPreset.LargeV3,
        });
        _factoryModel = modelId;
        return _factory;
    }

    private string DescribeDevice(List<string> nativeLog)
    {
        var loaded = RuntimeOptions.LoadedLibrary;
        string text;
        lock (nativeLog)
        {
            text = WhisperDevice.Describe(loaded?.ToString(), nativeLog);
        }

        // NVIDIA driver present but CUDA runtime not used: CUDA Toolkit is missing.
        if (_platform.Platform == OsPlatform.Windows && loaded is not (RuntimeLibrary.Cuda or RuntimeLibrary.Cuda12) &&
            File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll")))
        {
            text += " — NVIDIA CUDA için CUDA Toolkit 13 kurulabilir (daha hızlı)";
        }

        return text;
    }

    private static bool WhisperLoadFailure(Exception ex)
        => ex is WhisperModelLoadException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    private static Progress<DownloadProgress>? Scale(IProgress<TranscriptionProgress>? progress, TranscriptionStage stage, double from, double to, string detail)
        => progress is null ? null : new Progress<DownloadProgress>(p => progress.Report(new(stage, from + (p.Fraction * (to - from)), detail)));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "whisper.cpp {Level}: {Message}")]
    private partial void LogNative(string level, string message);

    [LoggerMessage(Level = LogLevel.Information, Message = "Whisper {Model} on {Device}, language {Language}")]
    private partial void LogStarting(string model, string device, string language);

    [LoggerMessage(Level = LogLevel.Information, Message = "Whisper finished: {Words} words, {Dropped} segments dropped by VAD, {Suspicious} flagged as possible hallucinations, {Elapsed}")]
    private partial void LogFinished(int words, int dropped, int suspicious, TimeSpan elapsed);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Region {Start}–{End}: {Language} ({Probability:0.00})")]
    private partial void LogRegion(TimeSpan start, TimeSpan end, string language, float probability);

    [LoggerMessage(Level = LogLevel.Information, Message = "Mixed languages: {Regions} regions detected as {Passes} ({Rechecked} rechecked by the recognition model) in {Elapsed}")]
    private partial void LogDetected(int regions, string passes, int rechecked, TimeSpan elapsed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Speakers: {Speakers} in {Turns} turns, {Overlaps} overlaps")]
    private partial void LogSpeakers(int speakers, int turns, int overlaps);

    [LoggerMessage(Level = LogLevel.Information, Message = "Speech regions: {Pieces}, audio {Original} packed to {Packed} in {Chunks} chunks")]
    private partial void LogPacked(TimeSpan original, TimeSpan packed, int pieces, int chunks);
}
