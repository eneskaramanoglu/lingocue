namespace LingoCue.Media;

public static class SupportedMedia
{
    /// <summary>Video containers the app opens, lowercase with leading dot.</summary>
    public static IReadOnlyList<string> VideoExtensions { get; } = [".mp4", ".mov", ".mkv", ".m4v"];

    /// <summary>Audio-only files: recognized and subtitled like a video, previewed on a blank picture.</summary>
    public static IReadOnlyList<string> AudioExtensions { get; } = [".wav", ".mp3", ".m4a", ".flac", ".aac", ".ogg", ".opus"];

    /// <summary>Everything the app opens as media.</summary>
    public static IReadOnlyList<string> MediaExtensions { get; } = [.. VideoExtensions, .. AudioExtensions];

    /// <summary>Case-insensitive on purpose: macOS/Windows users name files ".MP4" too.</summary>
    public static bool IsSupportedVideo(string path) => HasExtension(path, VideoExtensions);

    public static bool IsSupportedAudio(string path) => HasExtension(path, AudioExtensions);

    public static bool IsSupportedMedia(string path) => HasExtension(path, MediaExtensions);

    private static bool HasExtension(string path, IReadOnlyList<string> extensions)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path);
        return extensions.Any(e => string.Equals(e, extension, StringComparison.OrdinalIgnoreCase));
    }
}
