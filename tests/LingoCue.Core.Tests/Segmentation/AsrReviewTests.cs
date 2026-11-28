using LingoCue.Core.Projects;
using LingoCue.Core.Segmentation;
using LingoCue.Core.Subtitles;

namespace LingoCue.Core.Tests.Segmentation;

public class AsrReviewTests
{
    [Fact]
    public void Glossary_hints_use_the_preferred_spelling_of_source_terms()
    {
        GlossaryEntry[] glossary =
        [
            new() { Term = "kuzguncuk", Preferred = "Kuzguncuk", Suggested = true },
            new() { Term = "Kerem Yılmazer" },
            new() { Term = "Boğaz", Preferred = "the Bosphorus", TargetLanguage = "en" },
            new() { Term = "KUZGUNCUK" },
        ];

        AsrReview.SpellingHints(glossary).ShouldBe(["Kerem Yılmazer", "KUZGUNCUK"]); // confirmed first; duplicates dropped
    }

    [Fact]
    public void Lines_with_a_doubtful_word_are_flagged()
    {
        var sure = new Cue(1, TimeSpan.Zero, TimeSpan.FromSeconds(1), "Merhaba") { Words = { new Word("Merhaba", TimeSpan.Zero, TimeSpan.FromSeconds(1), 0.9) } };
        var doubtful = new Cue(2, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), "Altyazı M.K.")
        {
            Words = { new Word("Altyazı", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2.5), 0), new Word("M.K.", TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(3), 0) },
        };
        var gemini = new Cue(3, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5), "Tamam") { Words = { new Word("Tamam", TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5)) } };

        AsrReview.FlagDoubtful([sure, doubtful, gemini]).ShouldBe(1);

        doubtful.Marks.HasFlag(CueMarks.NeedsReview).ShouldBeTrue();
        sure.Marks.ShouldBe(CueMarks.None);
        gemini.Marks.ShouldBe(CueMarks.None); // no confidence reported
    }

    [Fact]
    public void Lines_with_two_people_talking_at_once_are_marked_for_review()
    {
        var talkedOver = new Cue(1, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(2), "Neden gidiyorsun?");
        var brushed = new Cue(2, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5), "Afiyet olsun.");
        var already = new Cue(3, TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8), "Evet.") { Marks = CueMarks.NeedsReview };
        TimeRange[] overlaps =
        [
            new(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2.5)), // 0.5 s inside the first line
            new(TimeSpan.FromSeconds(4.9), TimeSpan.FromSeconds(5.5)), // 0.1 s: a cross-fade, not talking over
            new(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(7)),
        ];

        AsrReview.FlagOverlaps([talkedOver, brushed, already], overlaps).ShouldBe(1); // the third was marked already

        talkedOver.Marks.HasFlag(CueMarks.NeedsReview).ShouldBeTrue();
        brushed.Marks.ShouldBe(CueMarks.None);
    }

    [Fact]
    public void A_cached_local_run_is_reused_only_for_the_same_speaker_count()
    {
        var run = new AsrRun { Engine = "whisper", Model = "m", Language = "tr", Diarized = true, SpeakerCount = 4 };

        run.Matches("whisper", "m", "tr", diarized: true, speakerCount: 4).ShouldBeTrue();
        run.Matches("whisper", "m", "tr", diarized: true, speakerCount: 3).ShouldBeFalse();
        new AsrRun { Engine = "gemini", Model = "m", Diarized = true }.Matches("gemini", "m", null, diarized: true).ShouldBeTrue();
    }
}
