using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using LingoCue.Core;
using LingoCue.Core.Formats;
using LingoCue.Media;

namespace LingoCue.App.Services;

public interface IFilePickerService
{
    /// <summary>Shows the OS file picker for a video; returns the local path or null when cancelled.</summary>
    Task<string?> PickVideoAsync();

    Task<string?> PickProjectAsync();

    Task<string?> PickSubtitleAsync();

    Task<string?> SaveProjectAsync(string suggestedName);

    Task<string?> SaveSubtitleAsync(ISubtitleFormat format, string suggestedName);

    Task<string?> PickStyleTemplateAsync();

    Task<string?> SaveStyleTemplateAsync(string suggestedName);

    /// <summary>A TrueType/OpenType font file to add to the project.</summary>
    Task<string?> PickFontAsync();

    /// <summary>Where to save an exported video (<c>.mp4</c> or <c>.mkv</c>).</summary>
    Task<string?> SaveVideoAsync(string suggestedName, string extension);

    /// <summary>A folder for several exported files.</summary>
    Task<string?> PickFolderAsync(string title);
}

internal sealed class FilePickerService : IFilePickerService
{
    private static readonly FilePickerFileType s_video = new(Strings.VideoOrAudio)
    {
        Patterns = [.. SupportedMedia.MediaExtensions.Select(e => "*" + e)],
        AppleUniformTypeIdentifiers = ["public.movie", "public.audio"],
        MimeTypes = ["video/*", "audio/*"],
    };

    private static readonly FilePickerFileType s_project = new(Strings.LingoCueProject)
    {
        Patterns = ["*" + AppInfo.ProjectFileExtension],
        AppleUniformTypeIdentifiers = ["public.json", "public.data"],
    };

    private static readonly FilePickerFileType s_subtitles = new(Strings.SubtitlesSRTVTTASS)
    {
        Patterns = [.. SubtitleFormats.AllExtensions.Select(e => "*" + e)],
        AppleUniformTypeIdentifiers = ["public.text", "public.data"],
    };

    private static readonly FilePickerFileType s_template = new(Strings.LingoCueStyleTemplateJSON)
    {
        Patterns = ["*.json"],
        AppleUniformTypeIdentifiers = ["public.json"],
        MimeTypes = ["application/json"],
    };

    private static readonly FilePickerFileType s_font = new(Strings.FontTTFOTF)
    {
        Patterns = ["*.ttf", "*.otf", "*.ttc"],
        AppleUniformTypeIdentifiers = ["public.truetype-ttf-font", "public.opentype-font", "public.font"],
    };

    public Task<string?> PickVideoAsync() => OpenAsync(Strings.OpenVideoOrAudio, s_video);

    public Task<string?> PickStyleTemplateAsync() => OpenAsync(Strings.ImportAStyleTemplate, s_template);

    public Task<string?> SaveStyleTemplateAsync(string suggestedName)
        => SaveAsync(Strings.ExportTheStyleTemplate, suggestedName, ".json", s_template);

    public Task<string?> PickFontAsync() => OpenAsync(Strings.AddAFontFile, s_font);

    public Task<string?> SaveVideoAsync(string suggestedName, string extension)
    {
        var type = new FilePickerFileType(extension switch { ".mkv" => Strings.MatroskaVideoMKV, ".mov" => "QuickTime video (MOV)", _ => "MP4 video" })
        {
            Patterns = ["*" + extension],
            AppleUniformTypeIdentifiers = [extension switch { ".mkv" => "public.movie", ".mov" => "com.apple.quicktime-movie", _ => "public.mpeg-4" }],
        };
        return SaveAsync(Strings.ExportTheVideo, suggestedName, extension, type);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        if (GetWindow() is not { } window)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public Task<string?> PickProjectAsync() => OpenAsync(Strings.OpenProject, s_project);

    public Task<string?> PickSubtitleAsync() => OpenAsync(Strings.ImportSubtitles, s_subtitles);

    public Task<string?> SaveProjectAsync(string suggestedName)
        => SaveAsync(Strings.SaveTheProject, suggestedName, AppInfo.ProjectFileExtension, s_project);

    public Task<string?> SaveSubtitleAsync(ISubtitleFormat format, string suggestedName)
    {
        ArgumentNullException.ThrowIfNull(format);
        var extension = format.Extensions[0];
        var type = new FilePickerFileType(format.Name)
        {
            Patterns = ["*" + extension],
            AppleUniformTypeIdentifiers = ["public.text"],
        };
        return SaveAsync(Strings.ExportTheSubtitles, suggestedName, extension, type);
    }

    private static async Task<string?> OpenAsync(string title, FilePickerFileType type)
    {
        if (GetWindow() is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [type, FilePickerFileTypes.All],
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private static async Task<string?> SaveAsync(string title, string suggestedName, string extension, FilePickerFileType type)
    {
        if (GetWindow() is not { } window)
        {
            return null;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = Path.ChangeExtension(suggestedName, extension),
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [type],
            ShowOverwritePrompt = true,
        });

        var path = file?.TryGetLocalPath();
        if (path is null)
        {
            return null;
        }

        // Some platforms return the name without the chosen extension.
        return string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase) ? path : path + extension;
    }

    private static Window? GetWindow()
        => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } ? window : null;
}
