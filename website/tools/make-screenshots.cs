#:project ../../src/LingoCue.App/LingoCue.App.csproj
#:package Avalonia.Headless@12.1.6
#:property PublishAot=false
#:property ManagePackageVersionsCentrally=false
// Takes the website's pictures of the app, in Turkish and in English. The windows are drawn in memory; nothing opens.
// The picture in the player is FFmpeg's, made from the app's own preview script, because mpv needs a real window.
// Usage (repository root): dotnet run --file website/tools/make-screenshots.cs
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HanumanInstitute.LibMpv.Avalonia;
using LingoCue.App.Playback;
using LingoCue.App.Services;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;
using LingoCue.Core.Fonts;
using LingoCue.Core.Formats;
using LingoCue.Core.Platform;
using LingoCue.Core.Projects;
using LingoCue.Core.Security;
using LingoCue.Core.Subtitles;
using LingoCue.Infrastructure.Platform;
using LingoCue.Llm.Providers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
var root = Directory.GetCurrentDirectory();
if (args.Length == 0)
{
    // The app takes its language once, when it starts: one process for each.
    var runs = ((string[])["tr", "en"]).Select(code => Process.Start(Environment.ProcessPath!, code)).ToList();
    foreach (var run in runs)
    {
        run.WaitForExit();
    }

    return runs.Max(r => r.ExitCode);
}

var language = args[0];
var texts = language == "tr" ? DemoTexts.Turkish : DemoTexts.English;
var output = Directory.CreateDirectory(Path.Combine(root, "website", "assets", "img", language)).FullName;
var work = Directory.CreateTempSubdirectory("lingocue-site-").FullName;
var assembly = typeof(MainWindow).Assembly;
assembly.GetType("LingoCue.App.Services.InterfaceCulture")!.GetMethod("Apply", Hidden)!.Invoke(null, [language]);

var film = Path.Combine(work, "film.mp4");
Speech.Write(Path.Combine(work, "speech.wav"), texts.Lines);
FFmpeg($"-loop 1 -framerate 30 -i \"{Path.Combine(root, "website", "tools", "skyline.webp")}\" -i speech.wav -vf scale=1920:1080:flags=lanczos:out_range=tv,format=yuv420p -color_range tv -c:v libx264 -preset veryfast -crf 14 -shortest film.mp4");
var project = Demo.Project(texts, film);
var projectFile = Path.Combine(work, texts.ProjectName + ".lingocue");
await ProjectSerializer.SaveAsync(project, projectFile);

var player = new DemoPlayer();
var services = new ServiceCollection();
services.AddLogging();
assembly.GetType("LingoCue.App.ServiceCollectionExtensions")!.GetMethod("AddLingoCue", Hidden)!
    .Invoke(null, [services, new DemoPlatform(new PlatformInfo(), work), new ConfigurationBuilder().Build()]);
services.AddSingleton<ISecretStore>(new NoSecrets());
services.AddSingleton<IVideoPlayer>(player);
services.AddSingleton(new ModelResolver(new DemoModels()));
File.WriteAllText(Path.Combine(work, "settings.json"), """{"updates":{"autoCheck":false}}""");
var provider = services.BuildServiceProvider();

var lifetime = new ClassicDesktopStyleApplicationLifetime { Args = [], ShutdownMode = ShutdownMode.OnExplicitShutdown };
AppBuilder.Configure(() => (LingoCue.App.App)Activator.CreateInstance(typeof(LingoCue.App.App), Hidden, null, [provider], null)!)
    .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithLifetime(lifetime);
var dialogs = new List<Window>();
Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => dialogs.Add(window));

var exitCode = 0;
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        await TakeAsync();
        Console.WriteLine($"{language}: pictures written to {output}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        exitCode = 1;
    }

    lifetime.Shutdown();
});
lifetime.Start([]);
Directory.Delete(work, recursive: true);
Environment.Exit(exitCode);
return exitCode;

async Task TakeAsync()
{
    var window = (MainWindow)lifetime.MainWindow!;
    var vm = (MainViewModel)window.DataContext!;
    provider.GetRequiredService<IThemeService>().Apply(AppTheme.Dark);
    (window.Width, window.Height) = (1600, 900);
    window.Show();
    await vm.OpenFileAsync(projectFile);
    await Task.Delay(2500); // the waveform

    var picture = new Image { Stretch = Stretch.Uniform };
    var video = window.GetVisualDescendants().OfType<MpvView>().Single();
    var panel = (Panel)video.GetVisualParent()!;
    panel.Children.Insert(panel.Children.IndexOf(video) + 1, picture);

    vm.Editor!.SelectedCue = vm.Editor.Cues[1];
    player.Seek(texts.Lines[1].Start + TimeSpan.FromSeconds(0.01));
    await Task.Delay(1000); // the preview script
    picture.Source = Frame(player.Subtitle!);
    await SaveAsync(window, "editor", cropStatusBar: true);

    vm.SelectedPanel = 1;
    vm.StyleEditor!.SelectedSection = (int)StyleSection.Box;
    await SaveAsync(window, "style", cropStatusBar: true);

    dialogs.Clear();
    vm.TranslateCommand.Execute(null);
    await Task.Delay(1500);
    var translate = dialogs.Single();
    foreach (var target in ((TranslateDialogViewModel)translate.DataContext!).Targets)
    {
        target.IsSelected = texts.Targets.Contains(target.Choice.Code);
    }

    await SaveAsync(translate, "translate");
    translate.Close();

    var measurer = new FontTextMeasurer(provider.GetRequiredService<IFontCatalog>(), projectFontDirectory: null);
    foreach (var (name, style, bilingual) in Demo.Looks(project))
    {
        project.Style = style;
        project.Presentation = project.Presentation with { Bilingual = project.Presentation.Bilingual with { Enabled = bilingual } };
        var script = Path.Combine(work, name + ".ass");
        File.WriteAllText(script, AssScriptBuilder.Build(project, project.ActiveTrack!, 1920, 1080, measurer: measurer));
        FFmpeg($"-i film.mp4 -vf \"setpts=PTS+{Seconds()}/TB,ass={name}.ass,scale=1280:720:flags=lanczos\" -frames:v 1 {name}.png");
        using var frame = SKBitmap.Decode(Path.Combine(work, name + ".png"));
        Write(frame, name);
    }
}

Bitmap Frame(string script)
{
    File.Copy(script, Path.Combine(work, "preview.ass"), overwrite: true);
    FFmpeg($"-i film.mp4 -vf \"setpts=PTS+{Seconds()}/TB,ass=preview.ass\" -frames:v 1 frame.png");
    return new Bitmap(Path.Combine(work, "frame.png"));
}

string Seconds() => (player.Position + TimeSpan.FromSeconds(1)).TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

async Task SaveAsync(Window window, string name, bool cropStatusBar = false)
{
    await Task.Delay(400);
    for (var i = 0; i < 3; i++)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    using var stream = new MemoryStream();
    using (var rendered = window.CaptureRenderedFrame()!)
    {
        rendered.Save(stream, new PngBitmapEncoderOptions());
    }

    stream.Position = 0;
    using var picture = SKBitmap.Decode(stream);
    if (!cropStatusBar)
    {
        Write(picture, name);
        return;
    }

    using var cropped = new SKBitmap();
    picture.ExtractSubset(cropped, new SKRectI(0, 0, picture.Width, picture.Height - 32));
    Write(cropped, name);
}

void Write(SKBitmap picture, string name)
{
    using var image = SKImage.FromBitmap(picture);
    using var data = image.Encode(SKEncodedImageFormat.Webp, 88);
    File.WriteAllBytes(Path.Combine(output, name + ".webp"), data.ToArray());
    Console.WriteLine($"{language}/{name}.webp {picture.Width}x{picture.Height}, {data.Size / 1024} KB");
}

void FFmpeg(string arguments)
{
    using var run = Process.Start(new ProcessStartInfo("ffmpeg", "-v error -y " + arguments) { WorkingDirectory = work })!;
    run.WaitForExit();
    if (run.ExitCode != 0)
    {
        throw new InvalidOperationException("FFmpeg failed: " + arguments);
    }
}

internal sealed record Line(double From, double To, string Text, string Recognized, string Translation)
{
    public TimeSpan Start => TimeSpan.FromSeconds(From);

    public TimeSpan End => TimeSpan.FromSeconds(To);
}

internal sealed record DemoTexts(string ProjectName, string Language, string SourceName, string CorrectedName, string TranslationName, string TranslationLanguage, string[] Targets, Line[] Lines)
{
    public static DemoTexts Turkish { get; } = new("İstanbul turu", "tr", "Kaynak", "Düzeltilmiş", "İngilizce", "en", ["en", "ko"],
    [
        new(0.120, 2.540, "Merhaba, bugün İstanbul'dayız.", "Merhaba, bugün İstanbul'dayız.", "Hello, we are in Istanbul today."),
        new(4.390, 8.028, "Boğaz'ın kıyısında ılık bir rüzgâr esiyor\nve martılar uçuşuyor.", "Boğazın kıyısında ılık bir rüzgar esiyor\nve martılar uçuşuyor.", "A warm breeze is blowing along the Bosphorus\nand the seagulls are flying."),
        new(9.320, 12.680, "Bu videoda size\nşehrin en güzel köşelerini göstereceğim.", "Bu videoda size\nşehrin en güzel köşelerini göstereceğim.", "In this video I will show you\nthe most beautiful corners of the city."),
        new(13.040, 14.530, "Hazırsanız başlayalım!", "Hazırsanız başlayalım", "If you are ready, let's begin!"),
        new(16.920, 21.190, "Rehberimiz Kerem Yılmazer,\nbizi Kuzguncuk ve Çengelköy'e götürecek.", "Rehberimiz Kerem Yılmazer,\nbizi Kuzguncuk ve Çengelköy'e götürecek.", "Our guide, Kerem Yılmazer,\nwill take us to Kuzguncuk and Çengelköy."),
        new(22.500, 25.300, "İlk durağımız sahildeki eski çay bahçesi.", "İlk durağımız sahildeki eski çay bahçesi.", "Our first stop is the old tea garden by the shore."),
        new(26.530, 27.730, "Görüşmek üzere!", "Görüşmek üzere!", "See you soon!"),
    ]);

    public static DemoTexts English { get; } = new("Istanbul tour", "en", "Source", "Corrected", "Spanish", "es", ["es", "ko"],
    [
        new(0.120, 2.540, "Hello! Today we are in Istanbul.", "Hello! Today we are in Istanbul.", "¡Hola! Hoy estamos en Estambul."),
        new(4.390, 8.028, "A warm breeze blows along the Bosphorus\nand the seagulls are out.", "A warm breeze blows along the bosporus\nand the sea gulls are out.", "Una brisa cálida sopla junto al Bósforo\ny las gaviotas revolotean."),
        new(9.320, 12.680, "In this video I'll show you\nthe most beautiful corners of the city.", "In this video I'll show you\nthe most beautiful corners of the city.", "En este vídeo les mostraré\nlos rincones más bonitos de la ciudad."),
        new(13.040, 14.530, "Ready? Let's begin!", "Ready let's begin", "¿Listos? ¡Empecemos!"),
        new(16.920, 21.190, "Our guide, Kerem Yılmazer,\nwill take us to Kuzguncuk and Çengelköy.", "Our guide, Kerem Yılmazer,\nwill take us to Kuzguncuk and Çengelköy.", "Nuestro guía, Kerem Yılmazer,\nnos llevará a Kuzguncuk y Çengelköy."),
        new(22.500, 25.300, "Our first stop is\nthe old tea garden by the sea.", "Our first stop is\nthe old tea garden by the sea.", "La primera parada es el viejo jardín de té junto al mar."),
        new(26.530, 27.730, "See you there!", "See you there!", "¡Nos vemos allí!"),
    ]);
}

internal static class Demo
{
    public static Project Project(DemoTexts texts, string film)
    {
        var project = new Project { VideoPath = film, SourceLanguage = texts.Language, Style = Style(BackgroundKind.BlockBox) };
        var source = Track(texts.SourceName, texts.Language, TrackKind.Source, null, texts.Lines.Select(l => (l, l.Recognized)));
        var corrected = Track(texts.CorrectedName, texts.Language, TrackKind.Corrected, source.Id, texts.Lines.Select(l => (l, l.Text)));
        var translation = Track(texts.TranslationName, texts.TranslationLanguage, TrackKind.Translation, corrected.Id, texts.Lines.Select(l => (l, l.Translation)));
        project.Tracks.AddRange([source, corrected, translation]);
        project.ActiveTrackId = corrected.Id;
        project.Presentation = new() { Bilingual = new() { Enabled = true, SecondaryTrackId = translation.Id } };
        project.Glossary.AddRange(((string[])["Kerem Yılmazer", "Kuzguncuk", "Çengelköy"]).Select(name => new GlossaryEntry { Term = name, Kind = GlossaryKind.ProperNoun, Locked = true }));
        return project;
    }

    public static IEnumerable<(string Name, SubtitleStyle Style, bool Bilingual)> Looks(Project project) =>
    [
        ("style-block", project.Style, true),
        ("style-band", Style(BackgroundKind.Band), false),
        ("style-line", Style(BackgroundKind.LineBox), false),
    ];

    private static SubtitleStyle Style(BackgroundKind kind)
    {
        var night = new AssColor(16, 18, 40, 216);
        var text = new SubtitleStyle { FontName = "Arial", FontSize = 54, Bold = true, Outline = 0, Shadow = 0, MarginV = 60 };
        return kind switch
        {
            BackgroundKind.BlockBox => text with { Background = new() { Kind = kind, Color = night, PaddingX = 26, PaddingY = 12, CornerRadius = 16 } },
            BackgroundKind.Band => text with { Background = new() { Kind = kind, Color = new(18, 38, 110, 225), PaddingY = 16, FrameWidth = 4, FrameColor = new(255, 214, 64) } },
            _ => text with { PrimaryColor = new(18, 18, 24), Background = new() { Kind = kind, Color = new(255, 255, 255, 235), PaddingX = 16, PaddingY = 6 } },
        };
    }

    private static SubtitleTrack Track(string name, string language, TrackKind kind, Guid? from, IEnumerable<(Line Line, string Text)> lines)
    {
        var track = new SubtitleTrack { Name = name, Language = language, Kind = kind, SourceTrackId = from };
        foreach (var (line, text) in lines)
        {
            var cue = track.AddCue(line.Start, line.End, text);
            cue.SourceCueId = from is null ? null : cue.Id;
        }

        return track;
    }
}

/// <summary>Noise with the rhythm of speech, for the waveform.</summary>
internal static class Speech
{
    private const int Rate = 16000;

    public static void Write(string path, Line[] lines)
    {
        var samples = new short[(int)((lines[^1].To + 1.5) * Rate)];
        var random = new Random(7);
        foreach (var line in lines)
        {
            for (var at = line.From + 0.05; at < line.To - 0.1;)
            {
                var (length, loud) = (0.09 + (random.NextDouble() * 0.16), 0.25 + (random.NextDouble() * 0.6));
                for (var i = (int)(at * Rate); i < (int)(Math.Min(at + length, line.To) * Rate); i++)
                {
                    var shape = Math.Sin(Math.PI * ((double)i / Rate - at) / length);
                    samples[i] = (short)(short.MaxValue * loud * shape * ((random.NextDouble() * 2) - 1));
                }

                at += length + (random.NextDouble() < 0.2 ? 0.12 : 0.01);
            }
        }

        using var writer = new BinaryWriter(File.Create(path));
        var bytes = samples.Length * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }
    }
}

/// <summary>A player without a picture: it is where it is told to be, and keeps the preview script.</summary>
internal sealed class DemoPlayer : IVideoPlayer
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string? Subtitle { get; private set; }

    public bool IsReady => true;

    public bool IsLoaded { get; private set; }

    public bool IsPlaying => false;

    public TimeSpan Position { get; private set; }

    public TimeSpan Duration { get; } = TimeSpan.FromSeconds(DemoTexts.English.Lines[^1].To + 1.5);

    public Task OpenAsync(string filePath, bool audioOnly = false)
    {
        IsLoaded = true;
        PropertyChanged?.Invoke(this, new(nameof(Duration)));
        PropertyChanged?.Invoke(this, new(nameof(IsLoaded)));
        return Task.CompletedTask;
    }

    public void Seek(TimeSpan position, bool exact = true)
    {
        Position = position;
        PropertyChanged?.Invoke(this, new(nameof(Position)));
    }

    public void LoadSubtitle(string path) => Subtitle = path;

    public void Play()
    {
    }

    public void Pause()
    {
    }

    public void TogglePlayPause()
    {
    }

    public void SeekRelative(TimeSpan offset) => Seek(Position + offset);

    public void StepFrame(bool forward)
    {
    }

    public void SetFontsDirectory(string? directory)
    {
    }

    public void Close()
    {
    }
}

/// <summary>Gemini with its real prices, but without a key or a request.</summary>
internal sealed class DemoModels : ILlmProvider
{
    private readonly GeminiProvider _gemini = new(() => null);

    public string Id => _gemini.Id;

    public string DisplayName => _gemini.DisplayName;

    public bool IsConfigured => true;

    public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<LlmModelInfo>>([new("gemini-3.8-flash", "Gemini 3.8 Flash")]);

    public IChatClient CreateChatClient(string modelId) => throw new NotSupportedException();

    public LlmPrice? PriceFor(string modelId) => _gemini.PriceFor(modelId);
}

internal sealed class NoSecrets : ISecretStore
{
    public bool IsSupported => true;

    public string? Read(string name) => null;

    public void Write(string name, string secret)
    {
    }

    public void Delete(string name)
    {
    }
}

/// <summary>This computer, but with settings of its own.</summary>
internal sealed class DemoPlatform(PlatformInfo real, string data) : IPlatformInfo
{
    public OsPlatform Platform => real.Platform;

    public string RuntimeIdentifier => real.RuntimeIdentifier;

    public string AppDataDirectory => data;

    public string LogDirectory => Path.Combine(data, "logs");

    public IReadOnlyList<string> ToolSearchDirectories => real.ToolSearchDirectories;

    public IReadOnlyList<string> FontDirectories => real.FontDirectories;

    public string NativeLibraryDirectory => real.NativeLibraryDirectory;

    public string GetExecutableFileName(string name) => real.GetExecutableFileName(name);
}
