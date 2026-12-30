using LingoCue.App.Services;
using LingoCue.Core.Projects;
using Microsoft.Extensions.Logging.Abstractions;

namespace LingoCue.App.Tests;

public sealed class RecoveryWriterTests : IDisposable
{
    private static readonly TimeSpan s_never = TimeSpan.FromHours(1);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lingocue-writer-" + Guid.NewGuid().ToString("N"));
    private readonly RecoveryStore _store;

    public RecoveryWriterTests() => _store = new RecoveryStore(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
        else if (File.Exists(_root))
        {
            File.Delete(_root);
        }
    }

    private RecoveryWriter Writer(TimeSpan interval) => new(_store, NullLogger<RecoveryWriter>.Instance, interval);

    private static RecoveryState State(string text)
    {
        var project = new Project();
        project.EnsureActiveTrack().AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(1), text);
        return new RecoveryState(ProjectSerializer.Serialize(project), [], new RecoveryInfo { DocumentName = text, SavedAt = DateTimeOffset.Now }, []);
    }

    private string? Written()
    {
        try
        {
            return Directory.Exists(_root) && Directory.EnumerateFiles(_root, "info.json", SearchOption.AllDirectories).FirstOrDefault() is { } file
                ? File.ReadAllText(file)
                : null;
        }
        catch (IOException)
        {
            return null; // being put in place at this moment
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        condition().ShouldBeTrue();
    }

    [Fact]
    public async Task Edits_wait_for_the_pause_and_a_result_does_not()
    {
        using var writer = Writer(s_never);
        writer.Update(State("harf"));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Written().ShouldBeNull();

        writer.Update(State("sonuç"), urgent: true);
        await Until(() => Written()?.Contains("sonuç", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Saved_work_leaves_nothing_behind_and_later_work_is_kept_again()
    {
        using (var writer = Writer(s_never))
        {
            writer.Update(State("bir"));
            writer.WriteNow();
            Written().ShouldNotBeNull();
            writer.Update(State("iki"));
            await writer.ClearAsync();
            Directory.EnumerateFileSystemEntries(_root).ShouldBeEmpty();

            writer.Update(State("üç"));
        }

        // Closing without saving or giving up (a crash with a last chance) writes what was waiting.
        using var found = _store.TakeAbandoned().ShouldHaveSingleItem();
        found.Info.DocumentName.ShouldBe("üç");
    }

    [Fact]
    public async Task A_recovered_copy_stays_the_same_copy_until_it_is_saved()
    {
        using (var crashed = Writer(s_never))
        {
            crashed.Update(State("bir"));
        }

        using var writer = Writer(s_never);
        var copy = writer.TakeAbandoned().ShouldHaveSingleItem();
        copy.Load();
        writer.Adopt(copy);
        writer.Update(State("iki"));
        writer.WriteNow();
        Written().ShouldNotBeNull().ShouldContain("iki");
        Directory.EnumerateDirectories(_root).Count().ShouldBe(1);

        await writer.ClearAsync();
        Directory.EnumerateDirectories(_root).ShouldBeEmpty();
    }

    [Fact]
    public async Task Saved_work_is_removed_also_when_a_scanner_holds_its_file_for_a_moment()
    {
        using var writer = Writer(s_never);
        writer.Update(State("bir"));
        writer.WriteNow();
        Task clearing;
        await using (new FileStream(Directory.EnumerateFiles(_root, "project.json", SearchOption.AllDirectories).Single(), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            clearing = writer.ClearAsync();
            await Task.Delay(300, TestContext.Current.CancellationToken);
        }

        await clearing;
        Directory.EnumerateFileSystemEntries(_root).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_disk_that_refuses_is_reported_once_and_tried_again()
    {
        await File.WriteAllTextAsync(_root, "a file where the folder should be", TestContext.Current.CancellationToken);
        using var writer = Writer(TimeSpan.FromMilliseconds(20));
        var reports = 0;
        writer.Failed += (_, _) => Interlocked.Increment(ref reports);

        writer.Update(State("bir"));
        await Until(() => Volatile.Read(ref reports) == 1);
        await Task.Delay(150, TestContext.Current.CancellationToken);
        Volatile.Read(ref reports).ShouldBe(1);

        File.Delete(_root);
        await Until(() => Written()?.Contains("bir", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Work_given_up_while_its_copy_is_being_made_leaves_nothing()
    {
        using var writer = Writer(TimeSpan.FromMinutes(1));
        for (var i = 0; i < 40; i++)
        {
            writer.Update(State("vazgeçilen"), urgent: true);
            SpinWait.SpinUntil(() => Directory.Exists(_root) && Directory.EnumerateDirectories(_root).Any(), TimeSpan.FromSeconds(5)).ShouldBeTrue();

            await writer.ClearAsync();

            Directory.EnumerateDirectories(_root).ShouldBeEmpty();
        }
    }
}
