using System.Diagnostics;
using System.Text;
using Avalonia.Threading;
using LingoCue.App.Playback;
using LingoCue.Core.Formats;
using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;
using Microsoft.Extensions.Logging;

namespace LingoCue.App.Services;

/// <summary>
/// Keeps the player's subtitle in sync with the editor: renders the active track to a temporary
/// ASS file (the same script burn-in will use) and asks mpv to (re)load it. Text edits are debounced;
/// style edits are live: they refresh at a steady pace, also while a slider is still moving.
/// </summary>
public sealed partial class SubtitlePreviewService : IDisposable
{
    private static readonly TimeSpan s_debounce = TimeSpan.FromMilliseconds(300);

    /// <summary>Pace of live refreshes: at best one per 30 ms, leaving the UI most of the time.</summary>
    private static readonly TimeSpan s_liveMinimum = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan s_liveMaximum = TimeSpan.FromSeconds(1);
    private readonly IVideoPlayer _player;
    private readonly ILogger<SubtitlePreviewService> _logger;
    private readonly DispatcherTimer _timer;
    private readonly string _path;
    private Func<string>? _pending;
    private bool _liveScheduled;
    private long _lastFlush;
    private TimeSpan _liveInterval = s_liveMinimum;

    public SubtitlePreviewService(IVideoPlayer player, ILogger<SubtitlePreviewService> logger)
    {
        _player = player;
        _logger = logger;
        var directory = Path.Combine(Path.GetTempPath(), "LingoCue");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, $"preview-{Environment.ProcessId}.ass");
        _timer = new DispatcherTimer { Interval = s_debounce };
        _timer.Tick += (_, _) => Flush();
    }

    public string PreviewPath => _path;

    /// <summary>
    /// Schedules a refresh with the latest state. Normally repeated calls within 300 ms collapse into one
    /// (typing); with <paramref name="live"/> the first call refreshes at once and the next ones keep a pace,
    /// so the picture follows a drag instead of waiting for it to stop.
    /// </summary>
    /// <param name="measurer">Measures text for rounded block boxes (they are square without it).</param>
    public void Request(Project project, SubtitleTrack? track, int videoWidth, int videoHeight, Core.Fonts.ITextMeasurer? measurer = null, bool live = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        var empty = new SubtitleTrack();
        _pending = () => AssScriptBuilder.Build(project, track ?? empty, videoWidth, videoHeight, measurer: measurer);
        if (!live)
        {
            _liveScheduled = false;
            Schedule(s_debounce);
            return;
        }

        if (_liveScheduled)
        {
            return; // the refresh already on its way takes the newest state
        }

        var wait = _lastFlush == 0 ? TimeSpan.Zero : _liveInterval - Stopwatch.GetElapsedTime(_lastFlush);
        if (wait <= TimeSpan.Zero)
        {
            Flush();
            return;
        }

        _liveScheduled = true;
        Schedule(wait);
    }

    private void Schedule(TimeSpan wait)
    {
        _timer.Stop();
        _timer.Interval = wait;
        _timer.Start();
    }

    /// <summary>Writes now (e.g. right after opening a video).</summary>
    public void Flush()
    {
        _timer.Stop();
        _liveScheduled = false;
        if (_pending is not { } build)
        {
            return;
        }

        _pending = null;
        var started = Stopwatch.GetTimestamp();
        try
        {
            File.WriteAllText(_path, build(), new UTF8Encoding(false));
            _player.LoadSubtitle(_path);
        }
        catch (IOException ex)
        {
            LogWriteFailed(ex, _path);
        }

        // A long project takes longer to write and load: slow the pace down instead of blocking the drag.
        _lastFlush = Stopwatch.GetTimestamp();
        var twice = 2 * Stopwatch.GetElapsedTime(started, _lastFlush);
        _liveInterval = twice < s_liveMinimum ? s_liveMinimum : twice > s_liveMaximum ? s_liveMaximum : twice;
    }

    public void Dispose()
    {
        _timer.Stop();
        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
            // mpv may still hold it on Windows; the temp folder is cleaned eventually.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not write preview subtitle {Path}")]
    private partial void LogWriteFailed(Exception ex, string path);
}
