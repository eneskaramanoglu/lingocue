using LingoCue.Core.Subtitles;
using LingoCue.Transcription.Diarization;

namespace LingoCue.Transcription.Tests;

public class SpeakerAssignmentTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static Word W(string text, double start, double end) => new(text, S(start), S(end), 0.9);

    [Fact]
    public void Words_take_the_speaker_that_covers_them_numbered_in_order_of_appearance()
    {
        // The clustering calls the first voice "2": labels follow who is heard first, not the cluster id.
        SpeakerTurn[] turns = [new(S(0), S(2), 2), new(S(2.2), S(4), 0)];
        Word[] words = [W("Merhaba", 0.1, 0.8), W("nasılsın", 0.9, 1.8), W("İyiyim", 2.3, 3.0)];

        var assigned = SpeakerAssignment.Assign(words, turns);

        assigned.Select(w => w.Speaker).ShouldBe(["Konuşmacı 1", "Konuşmacı 1", "Konuşmacı 2"]);
        assigned[0].Confidence.ShouldBe(0.9);
    }

    [Fact]
    public void A_word_between_turns_takes_the_nearest_speaker_within_a_second_else_the_one_before()
    {
        SpeakerTurn[] turns = [new(S(0), S(1), 0), new(S(1.6), S(3), 1)];
        Word[] words = [W("bir", 0.2, 0.8), W("iki", 1.4, 1.5), W("üç", 2.0, 2.5), W("dört", 6.0, 6.5)];

        SpeakerAssignment.Assign(words, turns).Select(w => w.Speaker)
            .ShouldBe(["Konuşmacı 1", "Konuşmacı 2", "Konuşmacı 2", "Konuşmacı 2"]);
    }

    [Fact]
    public void A_lone_word_barely_covered_by_another_speaker_follows_its_neighbours()
    {
        // "ve" (0.2 s): speaker 1 covers 0.08 s of it, speaker 0 only 0.05 s; its neighbours are speaker 0.
        SpeakerTurn[] turns = [new(S(0), S(1.05), 0), new(S(1.3), S(3), 0), new(S(1.0), S(1.08), 1)];
        Word[] words = [W("elma", 0.2, 0.9), W("ve", 1.0, 1.2), W("armut", 1.4, 2.0)];

        SpeakerAssignment.Assign(words, turns).Select(w => w.Speaker).Distinct().ShouldBe(["Konuşmacı 1"]);
    }

    [Fact]
    public void A_sentence_is_not_split_between_two_speakers()
    {
        // The turn edge falls inside the sentence; most of it is speaker 0.
        SpeakerTurn[] turns = [new(S(0), S(1.6), 0), new(S(1.6), S(4), 1)];
        Word[] words = [W("Ben", 1.1, 1.3), W("ne", 1.3, 1.5), W("yemek", 1.5, 1.7), W("isterdim?", 1.7, 1.9), W("Bilmem.", 2.6, 3.2)];

        SpeakerAssignment.Assign(words, turns).Select(w => w.Speaker)
            .ShouldBe(["Konuşmacı 1", "Konuşmacı 1", "Konuşmacı 1", "Konuşmacı 1", "Konuşmacı 2"]);
    }

    [Fact]
    public void Without_turns_words_are_left_as_they_are()
        => SpeakerAssignment.Assign([W("tek", 0, 1)], []).ShouldHaveSingleItem().Speaker.ShouldBeNull();

    [Fact]
    public void Overlaps_are_where_different_speakers_talk_at_once()
    {
        SpeakerTurn[] turns =
        [
            new(S(0), S(5), 0),
            new(S(4), S(6), 1),    // 4–5 with speaker 0
            new(S(4.5), S(5.5), 2), // joins it: 4–5.5
            new(S(10), S(12), 0),
            new(S(11.9), S(13), 1), // only 0.1 s: too short
            new(S(20), S(22), 1),
            new(S(21), S(23), 1),   // the same speaker twice is not an overlap
        ];

        SpeakerAssignment.Overlaps(turns, S(0.2)).ShouldBe([new TimeRange(S(4), S(5.5))]);
    }
}
