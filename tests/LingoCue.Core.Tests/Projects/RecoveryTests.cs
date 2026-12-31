using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;
using Shouldly;

namespace LingoCue.Core.Tests.Projects;

public sealed class RecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lingocue-recovery-" + Guid.NewGuid().ToString("N"));
    private readonly RecoveryStore _store;

    public RecoveryTests() => _store = new RecoveryStore(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AsrRun Run(string word) => new() { Engine = "gemini", Model = "m", CostUsd = 0.2m, Words = [new Word(word, TimeSpan.Zero, TimeSpan.FromSeconds(1))] };

    private static RecoveryState State(string text, DateTimeOffset at, params AsrRun[] runs) => State(text, at, null, runs);

    private static RecoveryState State(string text, DateTimeOffset at, UnfinishedRun[]? unfinished, params AsrRun[] runs)
    {
        var project = new Project { VideoPath = Path.Combine(Path.GetTempPath(), "çekim.mp4") };
        project.EnsureActiveTrack().AddCue(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), text);
        project.AsrRuns.AddRange(runs);
        var history = new ProjectHistory();
        history.Reset(project);
        return new RecoveryState(history.Current!, [.. project.AsrRuns], new RecoveryInfo { DocumentName = "çekim.lingocue", SavedAt = at, LineCount = 1 }, unfinished ?? []);
    }

    [Fact]
    public async Task Work_of_a_window_that_is_gone_comes_back_whole()
    {
        using (var copy = _store.Create())
        {
            await copy.WriteAsync(State("Şişli'de bir gün", DateTimeOffset.UtcNow, Run("Şişli")), Token);
        }

        using var found = _store.TakeAbandoned().ShouldHaveSingleItem();
        found.Info.DocumentName.ShouldBe("çekim.lingocue");
        found.Info.LineCount.ShouldBe(1);
        var project = found.Load();
        project.ActiveTrack!.Cues.ShouldHaveSingleItem().Text.ShouldBe("Şişli'de bir gün");
        project.VideoPath.ShouldBe(Path.Combine(Path.GetTempPath(), "çekim.mp4"));
        var run = project.AsrRuns.ShouldHaveSingleItem();
        run.CostUsd.ShouldBe(0.2m);
        run.Words.ShouldHaveSingleItem().Text.ShouldBe("Şişli");
    }

    [Fact]
    public async Task Work_of_an_open_window_is_not_offered()
    {
        using var open = _store.Create();
        await open.WriteAsync(State("bir", DateTimeOffset.UtcNow), Token);

        _store.TakeAbandoned().ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_windows_that_start_together_do_not_offer_the_same_work()
    {
        using (var copy = _store.Create())
        {
            await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow), Token);
        }

        var first = _store.TakeAbandoned().ShouldHaveSingleItem();
        new RecoveryStore(_root).TakeAbandoned().ShouldBeEmpty();

        first.Dispose(); // "Later"
        using var again = new RecoveryStore(_root).TakeAbandoned().ShouldHaveSingleItem();
        again.HasProject.ShouldBeTrue();
    }

    [Fact]
    public async Task The_newest_work_comes_first_and_deleted_work_is_gone()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (text, age) in ((string, int)[])[("eski", 3), ("yeni", 1), ("orta", 2)])
        {
            using var copy = _store.Create();
            await copy.WriteAsync(State(text, now.AddHours(-age)), Token);
        }

        var found = _store.TakeAbandoned();
        found.Select(c => c.Load().ActiveTrack!.Cues[0].Text).ShouldBe(["yeni", "orta", "eski"]);
        foreach (var copy in found)
        {
            copy.Delete();
        }

        _store.TakeAbandoned().ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(_root).ShouldBeEmpty();
    }

    [Fact]
    public async Task Recognition_runs_are_written_again_only_when_one_was_added()
    {
        using var copy = _store.Create();
        await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow, Run("bir")), Token);
        var runs = Directory.EnumerateFiles(_root, "runs.json", SearchOption.AllDirectories).Single();
        File.SetLastWriteTimeUtc(runs, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        await copy.WriteAsync(State("iki", DateTimeOffset.UtcNow, Run("bir")), Token);
        File.GetLastWriteTimeUtc(runs).Year.ShouldBe(2026);
        File.GetLastWriteTimeUtc(runs).Month.ShouldBe(1);

        await copy.WriteAsync(State("üç", DateTimeOffset.UtcNow, Run("bir"), Run("üç")), Token);
        copy.Load().AsrRuns.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Damaged_side_files_do_not_lose_the_lines()
    {
        using (var copy = _store.Create())
        {
            await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow, Run("bir")), Token);
        }

        foreach (var name in (string[])["info.json", "runs.json"])
        {
            await File.WriteAllTextAsync(Directory.EnumerateFiles(_root, name, SearchOption.AllDirectories).Single(), "{ yarım", Token);
        }

        using var found = _store.TakeAbandoned().ShouldHaveSingleItem();
        found.Info.SavedAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-5));
        found.Load().ActiveTrack!.Cues.Count.ShouldBe(1);
    }

    [Fact]
    public void A_window_that_is_just_starting_keeps_its_empty_folder()
    {
        var young = Directory.CreateDirectory(Path.Combine(_root, "young")).FullName;
        var old = Directory.CreateDirectory(Path.Combine(_root, "old")).FullName;
        Directory.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-2));

        _store.TakeAbandoned().ShouldBeEmpty();

        Directory.Exists(young).ShouldBeTrue();
        if (Directory.GetCreationTimeUtc(young) != Directory.GetCreationTimeUtc(old))
        {
            Directory.Exists(old).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Each_finished_part_of_a_run_replaces_the_one_before()
    {
        using var copy = _store.Create();
        var first = new UnfinishedRun { Engine = "gemini", Model = "m", FinishedParts = 1, Words = [new Word("bir", TimeSpan.Zero, TimeSpan.FromSeconds(1))] };
        await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow, [first]), Token);
        copy.Load().UnfinishedRuns.ShouldHaveSingleItem().Words[0].Text.ShouldBe("bir");

        await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow, [first with { FinishedParts = 2 }]), Token);
        copy.Load().UnfinishedRuns.ShouldHaveSingleItem().FinishedParts.ShouldBe(2);

        await copy.WriteAsync(State("bir", DateTimeOffset.UtcNow, [], Run("hepsi")), Token); // the run got to the end
        var project = copy.Load();
        project.UnfinishedRuns.ShouldBeEmpty();
        project.AsrRuns.ShouldHaveSingleItem();
    }
}
