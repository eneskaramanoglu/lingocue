using System.ComponentModel;
using System.Threading.Channels;
using LingoCue.App.Playback;
using LingoCue.App.Services;
using LingoCue.App.ViewModels;
using LingoCue.Core.Formats;
using LingoCue.Core.Platform;
using LingoCue.Core.Projects;
using LingoCue.Core.Security;
using LingoCue.Core.Settings;
using LingoCue.Core.Subtitles;
using LingoCue.Llm.Providers;
using LingoCue.Llm.Tests;
using LingoCue.Media.Audio;
using LingoCue.Media.Probing;
using LingoCue.Transcription;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LingoCue.App.Tests;

/// <summary>One run of the app on its own data folder. Disposing it is the end of the process, however it came.</summary>
internal sealed class RunningApp : IDisposable
{
    private readonly ServiceProvider _services;

    public RunningApp(string data)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLingoCue(new TestPlatform(data), new ConfigurationBuilder().Build());
        services.AddSingleton<IDialogService>(Dialogs);
        services.AddSingleton<IVideoPlayer>(new StillPlayer());
        services.AddSingleton<ISecretStore>(new NoSecrets());
        services.AddSingleton<IMediaProbe>(new OneMinuteProbe());
        services.AddSingleton<IWaveformService>(new NoWaveform());
        services.AddSingleton<ITranscriptionEngine>(Engine);
        services.AddSingleton<ILlmProvider>(Chosen);
        services.AddSingleton<ILlmProvider>(Usual);
        _services = services.BuildServiceProvider();
        Recovery = _services.GetRequiredService<RecoveryWriter>();
        Main = _services.GetRequiredService<MainViewModel>();
        Dialogs.Engine = Engine;
    }

    public MainViewModel Main { get; }

    public ISettingsStore Settings => _services.GetRequiredService<ISettingsStore>();

    public RecoveryWriter Recovery { get; }

    public Answers Dialogs { get; } = new();

    public PaidEngine Engine { get; } = new();

    /// <summary>The engine a test picks in the window of a correction or translation.</summary>
    public ScriptedProvider Chosen { get; } = new("chosen");

    /// <summary>The engine in the preferences.</summary>
    public ScriptedProvider Usual { get; } = new("usual");

    public void Dispose() => _services.Dispose();

    public static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        condition().ShouldBeTrue();
    }
}

internal sealed class Answers : IDialogService
{
    public List<string> Offered { get; } = [];

    public List<string> Messages { get; } = [];

    public List<string> Confirmations { get; } = [];

    public bool Recover { get; set; } = true;

    public bool Confirm { get; set; } = true;

    public UnsavedChangesChoice Unsaved { get; set; } = UnsavedChangesChoice.Cancel;

    public PaidEngine? Engine { get; set; }

    /// <summary>What the user does in the Transkribe window before pressing Başlat.</summary>
    public Action<TranscribeDialogViewModel>? Transcribing { get; set; }

    public CorrectOptions? Correction { get; set; }

    public TranslateOptions? Translation { get; set; }

    public int UnsavedQuestions { get; private set; }

    public Task<RecoveryCopy?> AskRecoveryAsync(RecoveryViewModel viewModel)
    {
        Offered.AddRange(viewModel.Rows.Select(r => r.Name));
        return Task.FromResult(Recover ? viewModel.Selected?.Copy : null);
    }

    public Task<UnsavedChangesChoice> AskUnsavedChangesAsync(string documentName)
    {
        UnsavedQuestions++;
        return Task.FromResult(Unsaved);
    }

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null)
    {
        Confirmations.Add(title);
        return Task.FromResult(Confirm);
    }

    public Task<TranscribeOptions?> AskTranscribeOptionsAsync(TranscribeDialogViewModel viewModel)
    {
        viewModel.SelectedEngine = Engine;
        Transcribing?.Invoke(viewModel);
        return Task.FromResult(viewModel.BuildResult());
    }

    public Task ShowMessageAsync(string title, string message)
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public Task<ImportMode> AskImportModeAsync(string fileName, string trackName, int existingLines) => throw new NotSupportedException();

    public Task ShowTracksAsync(TracksViewModel viewModel) => throw new NotSupportedException();

    public Task<bool> ShowSettingsAsync(SettingsViewModel viewModel) => throw new NotSupportedException();

    public Task<bool> EditGlossaryAsync(GlossaryViewModel viewModel) => throw new NotSupportedException();

    public Task<CorrectOptions?> AskCorrectOptionsAsync(CorrectDialogViewModel viewModel) => Task.FromResult(Correction);

    public Task<TranslateOptions?> AskTranslateOptionsAsync(TranslateDialogViewModel viewModel) => Task.FromResult(Translation);

    public Task<ExportChoice?> AskExportAsync(ExportDialogViewModel viewModel) => throw new NotSupportedException();

    public Task<string?> AskTextAsync(string title, string message, string initial, string confirmText) => throw new NotSupportedException();
}

/// <summary>Recognizes the minute of <see cref="OneMinuteProbe"/> in three parts, each when it is told to.</summary>
internal sealed class PaidEngine : ITranscriptionEngine
{
    private const int PartCount = 3;
    private const decimal PartCost = 0.1m;
    private static readonly TimeSpan s_partLength = TimeSpan.FromSeconds(20);
    private readonly Channel<bool> _answers = Channel.CreateUnbounded<bool>();

    /// <summary>The parts sent, in order: what is paid for.</summary>
    public List<int> Sent { get; } = [];

    public string Id => "paid";

    public string DisplayName => "Paid engine";

    public bool IsCloud => true;

    public bool SupportsDiarization => false;

    public IReadOnlyList<TranscriptionModel> Models { get; } = [new("m", "M", "test")];

    public string DefaultModelId => "m";

    public void Finish()
    {
        for (var i = 0; i < PartCount; i++)
        {
            FinishPart();
        }
    }

    public void FinishPart() => _answers.Writer.TryWrite(true);

    public void FailPart() => _answers.Writer.TryWrite(false);

    public Task<EngineAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) => Task.FromResult(EngineAvailability.Ready);

    public async Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, IProgress<TranscriptionProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var words = new List<Word>(request.Beginning?.Words ?? []);
        var first = (request.Beginning?.Parts ?? 0) + 1;
        for (var part = first; part <= PartCount; part++)
        {
            Sent.Add(part);
            if (!await _answers.Reader.ReadAsync(cancellationToken))
            {
                throw new TranscriptionException("429") { Remedy = "Kota doldu." };
            }

            var until = s_partLength * part;
            words.Add(new Word($"Bölüm{part}.", until - TimeSpan.FromSeconds(3), until - TimeSpan.FromSeconds(1)));
            if (part < PartCount)
            {
                request.OnPart?.Report(new RecognizedPart(until, part, [.. words], TimeSpan.FromSeconds(part), PartCost * part));
            }
        }

        var sent = PartCount - first + 1;
        return new TranscriptionResult(words, Id, "m", "tr", TimeSpan.FromSeconds(sent), EstimatedCostUsd: PartCost * sent);
    }
}

internal sealed class OneMinuteProbe : IMediaProbe
{
    public Task<MediaInfo> ProbeAsync(string filePath, CancellationToken cancellationToken = default)
        => Task.FromResult(new MediaInfo(filePath, "mp4", TimeSpan.FromMinutes(1), 1, new VideoStreamInfo(0, "h264", 1920, 1080, 25, 0), [new AudioStreamInfo(1, "aac", 2, 48000, null)]));
}

internal sealed class NoWaveform : IWaveformService
{
    public Task<Waveform?> GetAsync(string mediaPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default) => Task.FromResult<Waveform?>(null);
}

internal sealed class NoSecrets : ISecretStore
{
    public bool IsSupported => true;

    public string? Read(string name) => null;

    public void Write(string name, string secret)
    {
    }

    public void Delete(string name)
    {
    }
}

internal sealed class StillPlayer : IVideoPlayer
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsReady => true;

    public bool IsLoaded { get; private set; }

    public bool IsPlaying => false;

    public TimeSpan Position => TimeSpan.Zero;

    public TimeSpan Duration => TimeSpan.FromMinutes(1);

    public Task OpenAsync(string filePath, bool audioOnly = false)
    {
        IsLoaded = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLoaded)));
        return Task.CompletedTask;
    }

    public void Play()
    {
    }

    public void Pause()
    {
    }

    public void TogglePlayPause()
    {
    }

    public void Seek(TimeSpan position, bool exact = true)
    {
    }

    public void SeekRelative(TimeSpan offset)
    {
    }

    public void StepFrame(bool forward)
    {
    }

    public void LoadSubtitle(string path)
    {
    }

    public void SetFontsDirectory(string? directory)
    {
    }

    public void Close()
    {
    }
}

internal sealed class TestPlatform(string data) : IPlatformInfo
{
    public OsPlatform Platform => OsPlatform.Windows;

    public string RuntimeIdentifier => "test";

    public string AppDataDirectory => data;

    public string LogDirectory => Path.Combine(data, "logs");

    public IReadOnlyList<string> ToolSearchDirectories => [];

    public string NativeLibraryDirectory => data;

    public IReadOnlyList<string> FontDirectories => [];

    public string GetExecutableFileName(string name) => name;
}

/// <summary>A language model whose answers a test writes. It never calls anybody.</summary>
internal sealed class ScriptedProvider(string id) : ILlmProvider
{
    public string Id => id;

    public string DisplayName => id;

    public bool IsConfigured => true;

    /// <summary>Gets the messages and the number of the call, counted over all runs.</summary>
    public Func<IReadOnlyList<ChatMessage>, int, ChatResponse> Answer { get; set; } = (_, _) => throw new NotSupportedException("No answer was written.");

    /// <summary>The lines sent in each call; empty for the call that works out the context.</summary>
    public List<IReadOnlyList<int>> Sent { get; } = [];

    public List<string> Models { get; } = [];

    public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LlmModelInfo>>([]);

    public IChatClient CreateChatClient(string modelId)
    {
        Models.Add(modelId);
        return new FakeChatClient((messages, options, _) =>
        {
            var context = options?.ResponseFormat is ChatResponseFormatJson { SchemaName: "video_context" };
            Sent.Add(context ? [] : [.. FakeChatClient.RequestedLines(messages).Select(l => l.Id)]);
            return context
                ? FakeChatClient.Json("""{ "summary": "Gezi.", "tone": "samimi", "address": "siz", "speakers": [], "terms": [] }""")
                : Answer(messages, Sent.Count);
        });
    }

    public LlmPrice? PriceFor(string modelId) => null;
}
