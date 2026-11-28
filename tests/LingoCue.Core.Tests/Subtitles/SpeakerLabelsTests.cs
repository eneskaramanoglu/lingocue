using LingoCue.Core.Formats;
using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Tests.Subtitles;

public class SpeakerLabelsTests
{
    private static Cue C(int id, double start, string text, string? speaker)
        => new(id, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(start + 1), text) { Speaker = speaker };

    [Fact]
    public void A_name_is_written_only_when_the_speaker_changes()
    {
        Cue[] cues = [C(1, 0, "Merhaba.", "Enes"), C(2, 1, "Nasılsın?", "Enes"), C(3, 2, "İyiyim.", "Ayşe"), C(4, 3, "Sesiz.", null), C(5, 4, "Sen?", "Ayşe")];

        var labeled = SpeakerLabels.Apply(new PresentationOptions { ShowSpeakers = true }, cues);

        labeled.Select(c => c.Text).ShouldBe(["Enes: Merhaba.", "Nasılsın?", "Ayşe: İyiyim.", "Sesiz.", "Sen?"]);
        cues[0].Text.ShouldBe("Merhaba."); // the project's lines are not changed
    }

    [Fact]
    public void Without_the_option_lines_stay_as_they_are()
        => SpeakerLabels.Apply(new PresentationOptions(), [C(1, 0, "Merhaba.", "Enes")]).ShouldHaveSingleItem().Text.ShouldBe("Merhaba.");

    [Fact]
    public void The_preview_script_shows_the_names()
    {
        var project = new Project { Presentation = new PresentationOptions { ShowSpeakers = true } };
        var track = project.EnsureActiveTrack();
        track.Cues.AddRange([C(1, 0, "Merhaba.", "Enes"), C(2, 1, "Selam.", "Ayşe")]);

        var script = AssScriptBuilder.Build(project, track);

        script.ShouldContain("Enes: Merhaba.");
        script.ShouldContain("Ayşe: Selam.");
    }
}
