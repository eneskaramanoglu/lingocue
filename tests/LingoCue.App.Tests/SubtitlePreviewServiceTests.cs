using System.ComponentModel;
using LingoCue.App.Playback;
using LingoCue.App.Services;
using LingoCue.Core.Projects;
using Microsoft.Extensions.Logging.Abstractions;

namespace LingoCue.App.Tests;

public class SubtitlePreviewServiceTests
{
    private sealed class FakePlayer : IVideoPlayer
    {
        public List<string> Loaded { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public bool IsReady => true;

        public bool IsLoaded => true;

        public bool IsPlaying => false;

        public TimeSpan Position => TimeSpan.Zero;

        public TimeSpan Duration => TimeSpan.FromMinutes(1);

        public Task OpenAsync(string filePath, bool audioOnly = false) => Task.CompletedTask;

        public void Play() { }

        public void Pause() { }

        public void TogglePlayPause() { }

        public void Seek(TimeSpan position, bool exact = true) { }

        public void SeekRelative(TimeSpan offset) { }

        public void StepFrame(bool forward) { }

        public void LoadSubtitle(string path) => Loaded.Add(File.ReadAllText(path));

        public void SetFontsDirectory(string? directory) { }

        public void Close() { }
    }

    private static (Project Project, LingoCue.Core.Subtitles.SubtitleTrack Track) Sample()
    {
        var project = new Project();
        var track = project.EnsureActiveTrack();
        track.AddCue(TimeSpan.Zero, TimeSpan.FromSeconds(5), "satır");
        return (project, track);
    }

    [Fact]
    public Task A_live_edit_refreshes_during_the_drag_and_ends_on_the_last_value() => Headless.Run(async () =>
    {
        var player = new FakePlayer();
        using var service = new SubtitlePreviewService(player, NullLogger<SubtitlePreviewService>.Instance);
        var (project, track) = Sample();

        // A pointer move about every 15 ms: too close together for the 300 ms pause a text edit waits for.
        for (var size = 50; size < 70; size++)
        {
            project.Style = project.Style with { FontSize = size };
            service.Request(project, track, 1920, 1080, live: true);
            await Task.Delay(15);
        }

        player.Loaded.Count.ShouldBeGreaterThan(3);
        await Task.Delay(500);
        player.Loaded[^1].ShouldContain("Arial,69,");
    });

    [Fact]
    public Task A_text_edit_still_waits_for_a_pause() => Headless.Run(async () =>
    {
        var player = new FakePlayer();
        using var service = new SubtitlePreviewService(player, NullLogger<SubtitlePreviewService>.Instance);
        var (project, track) = Sample();

        for (var i = 0; i < 20; i++)
        {
            service.Request(project, track, 1920, 1080);
        }

        player.Loaded.ShouldBeEmpty();
        await Task.Delay(700);
        player.Loaded.Count.ShouldBe(1);
    });
}
