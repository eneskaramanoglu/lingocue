using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using LingoCue.Core.Projects;
using LingoCue.Core.Text;
using LingoCue.Transcription;
using LingoCue.Transcription.Diarization;
using LingoCue.Transcription.Gemini;
using LingoCue.Transcription.Whisper;

namespace LingoCue.App.ViewModels;

public sealed record LanguageOption(string? Code, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One language box of the "Karışık" choice.</summary>
public sealed partial class MixedLanguageChoice(string code, string name) : ObservableObject
{
    public string Code { get; } = code;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;
}

/// <param name="SpeakerCount">How many people speak, when a local engine separates speakers.</param>
/// <param name="Unfinished">An earlier run that stopped: only the rest is sent.</param>
public sealed record TranscribeOptions(ITranscriptionEngine Engine, string ModelId, string? Language, bool Diarize, AsrRun? CachedRun, int? SpeakerCount = null, UnfinishedRun? Unfinished = null);

/// <summary>Choices for a transcription run: engine, model, language, speakers, cache reuse.</summary>
public sealed partial class TranscribeDialogViewModel : ViewModelBase
{
    private readonly Project _project;
    private readonly TimeSpan _duration;
    private readonly long? _mediaBytes;

    /// <summary>Code of the "several languages" entry; the real selection is built from <see cref="MixedChoices"/>.</summary>
    public const string MixedCode = "mixed";

    /// <summary>Automatic detection, where null would mean "nothing chosen yet".</summary>
    public const string AutoCode = "auto";

    /// <param name="lastLanguage">The previous run's language in this session (may be mixed), or the preferred one; <see cref="AutoCode"/> for detection.</param>
    /// <param name="mediaBytes">With the duration: which recording this is, so an unfinished run of another one is not continued.</param>
    public TranscribeDialogViewModel(IEnumerable<ITranscriptionEngine> engines, Project project, TimeSpan duration, string? lastEngineId = null, string? lastLanguage = null,
        long? mediaBytes = null)
    {
        _project = project;
        _duration = duration;
        _mediaBytes = mediaBytes;
        Engines = [.. engines];

        // A paid run that stopped is what the window opens with, unless the speech was recognized in another way since.
        var stopped = project.UnfinishedRuns.LastOrDefault(r => r.IsOf(duration, mediaBytes) && Engines.Any(e => e.Id == r.Engine) &&
                                                                 project.AsrRuns.All(done => done.CreatedAt < r.UpdatedAt));
        if (stopped is not null)
        {
            lastEngineId = stopped.Engine;
            lastLanguage = stopped.Language ?? AutoCode;
        }

        Languages =
        [
            new("tr", Strings.Turkish),
            new(null, Strings.DetectAutomatically),
            new("en", Strings.English),
            new("de", Strings.German),
            new("fr", Strings.French),
            new("es", Strings.Spanish),
            new("ar", Strings.Arabic),
            new("ru", Strings.Russian),
            new("ko", Strings.Korean),
            new(MixedCode, Strings.MixedSeveralLanguages),
        ];
        MixedChoices = [.. Languages.Where(l => l.Code is not (null or MixedCode)).Select(l => new MixedLanguageChoice(l.Code!, l.Name))];
        foreach (var choice in MixedChoices)
        {
            choice.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MixedLanguageChoice.IsChecked))
                {
                    OnMixedChanged();
                }
            };
        }

        var initial = lastLanguage ?? project.SourceLanguage;
        var mixed = LanguageSelection.Mixed(initial);
        if (mixed.Count > 1)
        {
            foreach (var choice in MixedChoices)
            {
                choice.IsChecked = mixed.Contains(choice.Code);
            }

            SelectedLanguage = Languages.First(l => l.Code == MixedCode);
        }
        else
        {
            SelectedLanguage = Languages.FirstOrDefault(l => l.Code == (initial == AutoCode ? null : initial)) ?? Languages[0];
        }
        _fallBackWhenUnavailable = lastEngineId is null;
        SelectedEngine = Engines.FirstOrDefault(e => e.Id == (lastEngineId ?? DefaultEngineId)) ?? (Engines.Count > 0 ? Engines[0] : null);
        if (stopped is not null)
        {
            SelectedModel = Models.FirstOrDefault(m => m.Id == stopped.Model) ?? SelectedModel;
            Diarize = stopped.Diarized;
        }
    }

    /// <summary>
    /// Whisper (free, local) is the default while the app is being developed and tested, to avoid paid
    /// API calls; after its DTW/punctuation fixes it is usable on real footage. Gemini gave the best
    /// results on noisy multi-speaker video (docs/reports/asr-comparison.md) and stays one click away.
    /// The fallback below only matters if the default is ever switched back to a key-based engine.
    /// </summary>
    public const string DefaultEngineId = "whisper";

    private const string FallbackEngineId = "whisper";
    private bool _fallBackWhenUnavailable;

    [ObservableProperty]
    public partial string? Note { get; private set; }

    public IReadOnlyList<ITranscriptionEngine> Engines { get; }

    public IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>Languages offered for a mixed recording; at most <see cref="LanguageSelection.MaxMixed"/> can be ticked.</summary>
    public IReadOnlyList<MixedLanguageChoice> MixedChoices { get; }

    public bool IsMixed => SelectedLanguage.Code == MixedCode;

    /// <summary>The selection sent to the engine: one code, null (detect) or <c>tr+en+ko</c>.</summary>
    public string? EffectiveLanguage => IsMixed
        ? LanguageSelection.ForMixed(MixedChoices.Where(c => c.IsChecked).Select(c => c.Code))
        : SelectedLanguage.Code;

    public string MixedHint => MixedChoices.Count(c => c.IsChecked) < 2
        ? Strings.ChooseSpokenLanguages
        : Strings.MixedLanguageHelp;

    [ObservableProperty]
    public partial ITranscriptionEngine? SelectedEngine { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TranscriptionModel> Models { get; private set; } = [];

    [ObservableProperty]
    public partial TranscriptionModel? SelectedModel { get; set; }

    [ObservableProperty]
    public partial LanguageOption SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial bool Diarize { get; set; }

    /// <summary>The speaker count chosen last in this session: the next video is usually the same group.</summary>
    private static int s_lastSpeakerCount = 2;

    [ObservableProperty]
    public partial int SelectedSpeakerCount { get; set; } = s_lastSpeakerCount;

    public IReadOnlyList<int> SpeakerCounts { get; } = [.. Enumerable.Range(DiarizationModels.MinSpeakers, DiarizationModels.MaxSpeakers - DiarizationModels.MinSpeakers + 1)];

    /// <summary>A local engine separates speakers itself and needs to be told how many there are.</summary>
    public bool NeedsSpeakerCount => Diarize && CanDiarize && SelectedEngine is { IsCloud: false };

    private int? EffectiveSpeakerCount => NeedsSpeakerCount ? SelectedSpeakerCount : null;

    public string DiarizeHint => SelectedEngine is { IsCloud: false }
        ? Strings.DiarizationHelp
        : Strings.CloudDiarizationHelp;

    [ObservableProperty]
    public partial bool UseCache { get; set; } = true;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    [ObservableProperty]
    public partial string? Remedy { get; private set; }

    public bool CanDiarize => SelectedEngine?.SupportsDiarization == true;

    public AsrRun? CachedRun => SelectedEngine is null || SelectedModel is null
        ? null
        : _project.FindAsrRun(SelectedEngine.Id, SelectedModel.Id, EffectiveLanguage, Diarize && CanDiarize, EffectiveSpeakerCount);

    public bool HasCachedRun => CachedRun is not null;

    public string CachedRunText => CachedRun is { } run
        ? Strings.CachedResultInfo.With(run.CreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), run.Words.Count)
        : string.Empty;

    /// <summary>Go on where the earlier run stopped, instead of sending the whole recording again.</summary>
    [ObservableProperty]
    public partial bool GoOn { get; set; } = true;

    /// <summary>A complete result comes first: with it nothing has to be sent.</summary>
    public UnfinishedRun? UnfinishedRun => SelectedEngine is null || SelectedModel is null || (UseCache && HasCachedRun)
        ? null
        : _project.FindUnfinishedRun(SelectedEngine.Id, SelectedModel.Id, EffectiveLanguage, Diarize && CanDiarize, _duration, _mediaBytes);

    public bool HasUnfinishedRun => UnfinishedRun is not null;

    public string UnfinishedRunText => UnfinishedRun is { } run
        ? Strings.UnfinishedRunInfo.With(run.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), run.FinishedUntil, run.Remaining)
        : string.Empty;

    public string ModelInfo
    {
        get
        {
            if (SelectedModel is null)
            {
                return string.Empty;
            }

            var info = SelectedModel.Description;
            if (SelectedEngine is WhisperNetEngine whisper && SelectedModel.SizeBytes is { } size)
            {
                info += whisper.IsModelDownloaded(SelectedModel.Id)
                    ? Strings.ModelInstalled
                    : Strings.ModelToDownload.With(size / 1_000_000_000d);
            }

            if (SelectedEngine is GeminiTranscribeEngine)
            {
                info += GoOn && UnfinishedRun is { } run
                    ? Strings.TranscriptionRestCost.With(GeminiTranscribeEngine.EstimateCost(run.Remaining).ToString("0.000", CultureInfo.CurrentCulture))
                    : Strings.TranscriptionCost.With(GeminiTranscribeEngine.EstimateCost(_duration).ToString("0.000", CultureInfo.CurrentCulture));
            }

            return info;
        }
    }

    public bool CanStart => SelectedEngine is not null && SelectedModel is not null && (!IsMixed || LanguageSelection.IsMixed(EffectiveLanguage)) &&
                            (Problem is null || (UseCache && HasCachedRun));

    public TranscribeOptions? BuildResult()
        => CanStart
            ? new TranscribeOptions(SelectedEngine!, SelectedModel!.Id, EffectiveLanguage, Diarize && CanDiarize, UseCache ? CachedRun : null, EffectiveSpeakerCount,
                GoOn ? UnfinishedRun : null)
            : null;

    partial void OnSelectedEngineChanged(ITranscriptionEngine? value)
    {
        Models = value?.Models ?? [];
        SelectedModel = Models.FirstOrDefault(m => m.Id == value?.DefaultModelId) ?? Models.FirstOrDefault();
        OnPropertyChanged(nameof(CanDiarize));
        _ = RefreshAvailabilityAsync(value);
        Refresh();
    }

    partial void OnSelectedModelChanged(TranscriptionModel? value) => Refresh();

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        // Start a mixed choice from the project's language, the one spoken most often.
        if (value.Code == MixedCode && !MixedChoices.Any(c => c.IsChecked) &&
            MixedChoices.FirstOrDefault(c => c.Code == LanguageCodes.Primary(_project.SourceLanguage)) is { } main)
        {
            main.IsChecked = true;
        }

        Refresh();
    }

    partial void OnDiarizeChanged(bool value) => Refresh();

    partial void OnSelectedSpeakerCountChanged(int value)
    {
        s_lastSpeakerCount = value;
        Refresh();
    }

    partial void OnUseCacheChanged(bool value) => Refresh();

    partial void OnGoOnChanged(bool value) => Refresh();

    private async Task RefreshAvailabilityAsync(ITranscriptionEngine? engine)
    {
        Problem = null;
        Remedy = null;
        if (engine is null)
        {
            return;
        }

        var availability = await engine.CheckAvailabilityAsync();
        if (engine == SelectedEngine && !availability.IsAvailable)
        {
            // First open without a key: quietly use the local engine instead of a disabled dialog.
            if (_fallBackWhenUnavailable && engine.Id == DefaultEngineId &&
                Engines.FirstOrDefault(e => e.Id == FallbackEngineId) is { } fallback)
            {
                _fallBackWhenUnavailable = false;
                Note = Strings.FellBackToWhisper.With(availability.Problem, availability.Remedy);
                SelectedEngine = fallback;
                return;
            }

            Problem = availability.Problem;
            Remedy = availability.Remedy;
        }

        _fallBackWhenUnavailable = false;

        Refresh();
    }

    private void OnMixedChanged()
    {
        var full = MixedChoices.Count(c => c.IsChecked) >= LanguageSelection.MaxMixed;
        foreach (var choice in MixedChoices)
        {
            choice.IsEnabled = choice.IsChecked || !full;
        }

        OnPropertyChanged(nameof(MixedHint));
        Refresh();
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(IsMixed));
        OnPropertyChanged(nameof(NeedsSpeakerCount));
        OnPropertyChanged(nameof(DiarizeHint));
        OnPropertyChanged(nameof(EffectiveLanguage));
        OnPropertyChanged(nameof(ModelInfo));
        OnPropertyChanged(nameof(CachedRun));
        OnPropertyChanged(nameof(HasCachedRun));
        OnPropertyChanged(nameof(CachedRunText));
        OnPropertyChanged(nameof(UnfinishedRun));
        OnPropertyChanged(nameof(HasUnfinishedRun));
        OnPropertyChanged(nameof(UnfinishedRunText));
        OnPropertyChanged(nameof(CanStart));
    }
}
