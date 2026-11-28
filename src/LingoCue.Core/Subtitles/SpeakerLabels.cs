namespace LingoCue.Core.Subtitles;

/// <summary>
/// Writes the speaker's name in front of a line ("Enes: Afiyet olsun."), as subtitles do for several
/// speakers: only when the speaker changes, so a long turn is not repeated on every line.
/// </summary>
public static class SpeakerLabels
{
    /// <summary>Copies of the cues with labels, when the project asks for them; otherwise the cues themselves.</summary>
    public static List<Cue> Apply(PresentationOptions presentation, IEnumerable<Cue> cues)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(cues);
        if (!presentation.ShowSpeakers)
        {
            return [.. cues];
        }

        var result = new List<Cue>();
        string? previous = null;
        foreach (var cue in cues.OrderBy(c => c.Start))
        {
            if (cue.Speaker is { } speaker && !string.Equals(speaker, previous, StringComparison.Ordinal))
            {
                var labeled = cue.Clone();
                labeled.Text = $"{speaker}: {cue.Text}";
                result.Add(labeled);
            }
            else
            {
                result.Add(cue);
            }

            previous = cue.Speaker ?? previous;
        }

        return result;
    }

    /// <summary>A copy of the track with labels for text exports (SRT, VTT, soft subtitles).</summary>
    public static SubtitleTrack Apply(PresentationOptions presentation, SubtitleTrack track)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(track);
        if (!presentation.ShowSpeakers)
        {
            return track;
        }

        return new SubtitleTrack
        {
            Id = track.Id,
            Name = track.Name,
            Language = track.Language,
            Kind = track.Kind,
            SourceTrackId = track.SourceTrackId,
            Cues = Apply(presentation, track.Cues),
        };
    }
}
