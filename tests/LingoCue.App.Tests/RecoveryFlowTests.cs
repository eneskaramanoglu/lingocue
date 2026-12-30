using System.ComponentModel;
using LingoCue.App.Playback;
using LingoCue.App.Services;
using LingoCue.App.ViewModels;
using LingoCue.Core.Formats;
using LingoCue.Core.Platform;
using LingoCue.Core.Projects;
using LingoCue.Core.Security;
using LingoCue.Core.Subtitles;
using LingoCue.Media.Audio;
using LingoCue.Media.Probing;
using LingoCue.Transcription;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LingoCue.App.Tests;

/// <summary>Unsaved work after a crash, with the real services of the app and stand-ins for the player, the engine and the dialogs.</summary>
public sealed class RecoveryFlowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lingocue-recovery-flow-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string ProjectFile => Path.Combine(_folder, "belgesel.lingocue");

    private int Copies => Directory.Exists(Path.Combine(_folder, "recovery")) ? Directory.GetDirectories(Path.Combine(_folder, "recovery")).Length : 0;

    private async Task<string> SavedProjectAsync(string? video = null)
    {
        var project = new Project { VideoPath = video };
        project.EnsureActiveTrack().AddCue(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), "ilk hâli");
        await ProjectSerializer.SaveAsync(project, ProjectFile);
        return ProjectFile;
    }

    private string Video()
    {
        var path = Path.Combine(_folder, "çekim.mp4");
        File.WriteAllText(path, "not a real video; the probe is a stand-in");
        return path;
    }

    /// <summary>Opens the saved project, changes its line and ends without saving, as a crash does.</summary>
    private async Task CrashWithAsync(string text)
    {
        using var app = new RunningApp(_folder);
        await app.Main.OpenFileAsync(await SavedProjectAsync());
        app.Main.Editor!.Cues[0].Text = text;
        app.Main.IsDirty.ShouldBeTrue();
        await Task.Delay(600); // the pause after which an edit is recorded
    }

    [Fact]
    public Task Unsaved_work_comes_back_and_is_gone_once_it_is_saved() => Headless.Run(async () =>
    {
        await CrashWithAsync("Şişli'de düzeltilmiş hâli");
        (await File.ReadAllTextAsync(ProjectFile)).ShouldContain("ilk h");

        using var app = new RunningApp(_folder);
        (await app.Main.OfferRecoveryAsync()).ShouldBeTrue();
        app.Dialogs.Offered.ShouldBe(["belgesel.lingocue"]);
        app.Main.Editor!.Cues.ShouldHaveSingleItem().Text.ShouldBe("Şişli'de düzeltilmiş hâli");
        app.Main.ProjectPath.ShouldBe(ProjectFile);
        app.Main.IsDirty.ShouldBeTrue();
        Copies.ShouldBe(1);

        await app.Main.SaveProjectCommand.ExecuteAsync(null);
        app.Main.IsDirty.ShouldBeFalse();
        (await ProjectSerializer.LoadAsync(ProjectFile)).ActiveTrack!.Cues[0].Text.ShouldBe("Şişli'de düzeltilmiş hâli");
        await app.Recovery.ClearAsync();
        Copies.ShouldBe(0);
    });

    [Fact]
    public Task Later_keeps_the_work_for_the_next_start() => Headless.Run(async () =>
    {
        await CrashWithAsync("sonraya kalan");
        using (var app = new RunningApp(_folder) { Dialogs = { Recover = false } })
        {
            (await app.Main.OfferRecoveryAsync()).ShouldBeFalse();
            app.Main.Project.ShouldBeNull();
        }

        using var next = new RunningApp(_folder);
        (await next.Main.OfferRecoveryAsync()).ShouldBeTrue();
        next.Main.Editor!.Cues[0].Text.ShouldBe("sonraya kalan");
    });

    [Fact]
    public Task Closing_without_saving_gives_the_work_up() => Headless.Run(async () =>
    {
        using (var app = new RunningApp(_folder))
        {
            await app.Main.OpenFileAsync(await SavedProjectAsync());
            app.Main.Editor!.Cues[0].Text = "istenmeyen";
            app.Dialogs.Unsaved = UnsavedChangesChoice.Cancel;
            (await app.Main.ConfirmCloseAsync()).ShouldBeFalse();
            await Until(() => Copies == 1); // the question may never be answered: the computer is shutting down

            app.Dialogs.Unsaved = UnsavedChangesChoice.Discard;
            (await app.Main.ConfirmCloseAsync()).ShouldBeTrue();
            Copies.ShouldBe(0);
        }

        using var next = new RunningApp(_folder);
        (await next.Main.OfferRecoveryAsync()).ShouldBeFalse();
        next.Dialogs.Offered.ShouldBeEmpty();
    });

    [Fact]
    public Task Undoing_everything_leaves_nothing_to_recover() => Headless.Run(async () =>
    {
        using (var app = new RunningApp(_folder))
        {
            await app.Main.OpenFileAsync(await SavedProjectAsync());
            app.Main.Editor!.Cues[0].Text = "vazgeçilen";
            app.Main.UndoCommand.Execute(null);
            app.Main.IsDirty.ShouldBeFalse();
        }

        Copies.ShouldBe(0);
    });

    [Fact]
    public Task A_file_that_changed_since_is_not_overwritten() => Headless.Run(async () =>
    {
        await CrashWithAsync("kurtarılan");
        await File.AppendAllTextAsync(ProjectFile, " ");
        File.SetLastWriteTimeUtc(ProjectFile, DateTime.UtcNow.AddMinutes(1));

        using var app = new RunningApp(_folder);
        (await app.Main.OfferRecoveryAsync()).ShouldBeTrue();
        app.Main.ProjectPath.ShouldBeNull();
        app.Main.Editor!.Cues[0].Text.ShouldBe("kurtarılan");
        app.Dialogs.Messages.ShouldHaveSingleItem().ShouldContain(ProjectFile);
    });

    [Fact]
    public Task A_transcription_is_kept_at_once_and_stays_unsaved_work_after_undo() => Headless.Run(async () =>
    {
        using (var app = new RunningApp(_folder))
        {
            await app.Main.OpenFileAsync(Video());
            app.Engine.Finish();
            await app.Main.TranscribeCommand.ExecuteAsync(null);
            app.Main.Editor!.Cues.ShouldNotBeEmpty();
            await Until(() => Copies == 1); // well before the pause between two copies

            app.Main.UndoCommand.Execute(null);
            app.Main.Editor.Cues.ShouldBeEmpty();
            app.Main.IsDirty.ShouldBeTrue();
        }

        using var next = new RunningApp(_folder);
        (await next.Main.OfferRecoveryAsync()).ShouldBeTrue();
        next.Main.Project!.AsrRuns.ShouldHaveSingleItem().CostUsd.ShouldBe(0.35m);
        next.Main.Project.VideoPath.ShouldBe(Path.Combine(_folder, "çekim.mp4"));
    });

    [Fact]
    public Task Closing_during_a_transcription_asks_first() => Headless.Run(async () =>
    {
        using var app = new RunningApp(_folder);
        await app.Main.OpenFileAsync(Video());
        var running = app.Main.TranscribeCommand.ExecuteAsync(null);
        app.Main.IsDirty.ShouldBeFalse();
        app.Main.CanCancel.ShouldBeTrue();

        app.Dialogs.Confirm = false;
        (await app.Main.ConfirmCloseAsync()).ShouldBeFalse();
        app.Dialogs.Confirmations.ShouldBe(["İşlem sürüyor"]);
        running.IsCompleted.ShouldBeFalse();

        app.Dialogs.Confirm = true;
        (await app.Main.ConfirmCloseAsync()).ShouldBeTrue();
        await running;
        app.Main.Project!.AsrRuns.ShouldBeEmpty();
    });

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        condition().ShouldBeTrue();
    }

    /// <summary>One run of the app on its own data folder. Disposing it is the end of the process, however it came.</summary>
    private sealed class RunningApp : IDisposable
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
            _services = services.BuildServiceProvider();
            Recovery = _services.GetRequiredService<RecoveryWriter>();
            Main = _services.GetRequiredService<MainViewModel>();
            Dialogs.Engine = Engine;
        }

        public MainViewModel Main { get; }

        public RecoveryWriter Recovery { get; }

        public Answers Dialogs { get; } = new();

        public PaidEngine Engine { get; } = new();

        public void Dispose() => _services.Dispose();
    }

    private sealed class Answers : IDialogService
    {
        public List<string> Offered { get; } = [];

        public List<string> Messages { get; } = [];

        public List<string> Confirmations { get; } = [];

        public bool Recover { get; set; } = true;

        public bool Confirm { get; set; } = true;

        public UnsavedChangesChoice Unsaved { get; set; } = UnsavedChangesChoice.Cancel;

        public PaidEngine? Engine { get; set; }

        public Task<RecoveryCopy?> AskRecoveryAsync(RecoveryViewModel viewModel)
        {
            Offered.AddRange(viewModel.Rows.Select(r => r.Name));
            return Task.FromResult(Recover ? viewModel.Selected?.Copy : null);
        }

        public Task<UnsavedChangesChoice> AskUnsavedChangesAsync(string documentName) => Task.FromResult(Unsaved);

        public Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null)
        {
            Confirmations.Add(title);
            return Task.FromResult(Confirm);
        }

        public Task<TranscribeOptions?> AskTranscribeOptionsAsync(TranscribeDialogViewModel viewModel)
            => Task.FromResult<TranscribeOptions?>(new TranscribeOptions(Engine!, Engine!.DefaultModelId, "tr", Diarize: false, CachedRun: null));

        public Task ShowMessageAsync(string title, string message)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task<ImportMode> AskImportModeAsync(string fileName, string trackName, int existingLines) => throw new NotSupportedException();

        public Task ShowTracksAsync(TracksViewModel viewModel) => throw new NotSupportedException();

        public Task<bool> ShowSettingsAsync(SettingsViewModel viewModel) => throw new NotSupportedException();

        public Task<bool> EditGlossaryAsync(GlossaryViewModel viewModel) => throw new NotSupportedException();

        public Task<CorrectOptions?> AskCorrectOptionsAsync(CorrectDialogViewModel viewModel) => throw new NotSupportedException();

        public Task<TranslateOptions?> AskTranslateOptionsAsync(TranslateDialogViewModel viewModel) => throw new NotSupportedException();

        public Task<ExportChoice?> AskExportAsync(ExportDialogViewModel viewModel) => throw new NotSupportedException();

        public Task<string?> AskTextAsync(string title, string message, string initial, string confirmText) => throw new NotSupportedException();
    }

    /// <summary>Runs until it is told to finish or is cancelled.</summary>
    private sealed class PaidEngine : ITranscriptionEngine
    {
        private readonly TaskCompletionSource _finish = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Id => "paid";

        public string DisplayName => "Paid engine";

        public bool IsCloud => true;

        public bool SupportsDiarization => false;

        public IReadOnlyList<TranscriptionModel> Models { get; } = [new("m", "M", "test")];

        public string DefaultModelId => "m";

        public void Finish() => _finish.TrySetResult();

        public Task<EngineAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) => Task.FromResult(EngineAvailability.Ready);

        public async Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, IProgress<TranscriptionProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            await _finish.Task.WaitAsync(cancellationToken);
            return new TranscriptionResult([new Word("Merhaba.", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2))], Id, "m", "tr", TimeSpan.FromSeconds(3), EstimatedCostUsd: 0.35m);
        }
    }

    private sealed class OneMinuteProbe : IMediaProbe
    {
        public Task<MediaInfo> ProbeAsync(string filePath, CancellationToken cancellationToken = default)
            => Task.FromResult(new MediaInfo(filePath, "mp4", TimeSpan.FromMinutes(1), 1, new VideoStreamInfo(0, "h264", 1920, 1080, 25, 0), [new AudioStreamInfo(1, "aac", 2, 48000, null)]));
    }

    private sealed class NoWaveform : IWaveformService
    {
        public Task<Waveform?> GetAsync(string mediaPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default) => Task.FromResult<Waveform?>(null);
    }

    private sealed class NoSecrets : ISecretStore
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

    private sealed class StillPlayer : IVideoPlayer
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

    private sealed class TestPlatform(string data) : IPlatformInfo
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
}
