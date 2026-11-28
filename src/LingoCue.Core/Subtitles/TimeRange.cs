namespace LingoCue.Core.Subtitles;

/// <summary>A stretch of time in the media.</summary>
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;

    /// <summary>How long this range and another one share.</summary>
    public TimeSpan OverlapWith(TimeSpan start, TimeSpan end)
    {
        var from = Start > start ? Start : start;
        var to = End < end ? End : end;
        return to > from ? to - from : TimeSpan.Zero;
    }
}
