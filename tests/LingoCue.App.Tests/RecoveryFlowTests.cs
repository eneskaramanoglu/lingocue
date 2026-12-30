using LingoCue.App.Services;
using LingoCue.Core.Formats;
using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;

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
            await RunningApp.Until(() => Copies == 1); // the question may never be answered: the computer is shutting down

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
            await RunningApp.Until(() => Copies == 1); // well before the pause between two copies

            app.Main.UndoCommand.Execute(null);
            app.Main.Editor.Cues.ShouldBeEmpty();
            app.Main.IsDirty.ShouldBeTrue();
        }

        using var next = new RunningApp(_folder);
        (await next.Main.OfferRecoveryAsync()).ShouldBeTrue();
        next.Main.Project!.AsrRuns.ShouldHaveSingleItem().CostUsd.ShouldBe(0.3m);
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

}
