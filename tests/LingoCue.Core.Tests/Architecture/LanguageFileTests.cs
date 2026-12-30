using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LingoCue.Core.Tests.Architecture;

/// <summary>What people read comes from the language files (<c>Resources/*.resx</c>), never from the code or the views.</summary>
public partial class LanguageFileTests
{
    /// <summary>Turkish that is data, not something the app says: these stay where they are.</summary>
    private static readonly Dictionary<string, string> s_turkishData = new(StringComparer.Ordinal)
    {
        ["BreakRules.cs"] = "words a subtitle line must not break after",
        ["TextLanguageGuess.cs"] = "common words that give a language away",
        ["FontFileReader.cs"] = "letters a font is checked for",
        ["WhisperHallucinations.cs"] = "sentences Whisper makes up from silence",
        ["WhisperNetEngine.cs"] = "a sample sentence that primes Whisper",
        ["TranscriptionContracts.cs"] = "vowels of laughter",
        ["LanguageCodes.cs"] = "languages named in themselves",
        ["ContextExtractor.cs"] = "prompts and the values the model answers with",
        ["Tasks.cs"] = "prompts",
        ["ILineTask.cs"] = "prompts",
        ["GlossaryViewModel.cs"] = "form of address, saved in the project",
    };

    /// <summary>Names and keys that read the same in every language.</summary>
    private static readonly HashSet<string> s_names = new(StringComparer.Ordinal)
    {
        "LingoCue", "Avalonia", "mpv (libmpv)", "libass", "FFmpeg", "whisper.cpp / Whisper.net", "Silero VAD", "Google Gen AI .NET SDK",
        "Microsoft.Extensions.AI", "Velopack", "CommunityToolkit.Mvvm, Serilog", "Inter, Material Design Icons", "Google Gemini", "Height",
        "MP4, MOV, MKV · WAV, MP3, M4A, FLAC · SRT, VTT, ASS · .lingocue",
    };

    /// <summary>English texts that name something Turkish.</summary>
    private static readonly HashSet<string> s_turkishInEnglish = new(StringComparer.Ordinal) { "UppercaseTip", "FontLacksTurkish" };

    /// <summary>Places in Windows, which the guides also point to.</summary>
    private static readonly HashSet<string> s_windowsPlaces = new(StringComparer.Ordinal)
    {
        "Ek bilgi → Yine de çalıştır", "Ayarlar → Uygulamalar → LingoCue → Kaldır", "More info → Run anyway", "Settings → Apps → LingoCue → Uninstall",
    };

    [Fact]
    public void Views_take_their_texts_from_the_language_file()
    {
        var offenders = Files("*.axaml")
            .SelectMany(file => TextAttribute().Matches(File.ReadAllText(file)).Select(m => (File: file, Text: m.Groups["text"].Value)))
            .Where(t => Word().IsMatch(t.Text) && !s_names.Contains(t.Text) && !Shortcut().IsMatch(t.Text))
            .Select(t => $"{Path.GetFileName(t.File)}: {t.Text}")
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Code_has_no_Turkish_texts()
    {
        var offenders = Files("*.cs")
            .Where(file => !s_turkishData.ContainsKey(Path.GetFileName(file)))
            .SelectMany(file => File.ReadLines(file).Select((line, i) => (Where: $"{Path.GetFileName(file)}:{i + 1}", Line: Comment().Replace(line, string.Empty))))
            .Where(l => TurkishText().IsMatch(l.Line))
            .Select(l => $"{l.Where}: {l.Line.Trim()}")
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Menu_entries_take_their_texts_from_the_language_file()
        => Files("AppMenu.cs").SelectMany(File.ReadLines).Where(l => MenuText().IsMatch(l)).ShouldBeEmpty();

    [Fact]
    public void Every_text_in_a_language_file_is_used()
    {
        var used = Files("*.cs").Concat(Files("*.axaml"))
            .SelectMany(file => Use().Matches(File.ReadAllText(file)).Select(m => m.Value))
            .ToHashSet(StringComparer.Ordinal);

        var unused = LanguageFiles()
            .SelectMany(file => Keys(file).Select(key => $"{Path.GetFileNameWithoutExtension(file).Split('.')[0]}.{key}"))
            .Where(key => !used.Contains(key))
            .ToList();

        unused.ShouldBeEmpty();
    }

    [Fact]
    public void Every_translation_has_the_same_texts_with_the_same_values()
    {
        var problems = new List<string>();
        foreach (var file in LanguageFiles().Where(f => Path.GetFileName(f).Count(c => c == '.') == 2))
        {
            var name = Path.GetFileName(file);
            var original = Texts(Path.Combine(Path.GetDirectoryName(file)!, name.Split('.')[0] + ".resx"));
            var translated = Texts(file);
            problems.AddRange(original.Keys.Except(translated.Keys).Select(key => $"{name}: {key} is missing"));
            problems.AddRange(translated.Keys.Except(original.Keys).Select(key => $"{name}: {key} is not in the Turkish file"));
            foreach (var (key, text) in translated)
            {
                if (original.TryGetValue(key, out var turkish) && !Values(turkish).SetEquals(Values(text)))
                {
                    problems.Add($"{name}: {key} uses other values: {turkish} / {text}");
                }
            }
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void English_texts_have_no_Turkish_left()
        => LanguageFiles().Where(f => f.EndsWith(".en.resx", StringComparison.Ordinal))
            .SelectMany(Texts)
            .Where(t => TurkishLetter().IsMatch(t.Value) && !s_turkishInEnglish.Contains(t.Key))
            .Select(t => $"{t.Key}: {t.Value}")
            .ShouldBeEmpty();

    /// <summary>"**Preferences → General**" in a guide has to be what the app shows in that language.</summary>
    [Theory]
    [InlineData("Strings.resx", "tr-TR")]
    [InlineData("Strings.en.resx", "en-US")]
    public void The_guide_names_the_places_the_app_shows(string languageFile, string culture)
    {
        var texts = Texts(LanguageFiles().Single(f => Path.GetFileName(f) == languageFile));
        var shown = texts.Values.Select(Plain).ToHashSet(StringComparer.Create(CultureInfo.GetCultureInfo(culture), ignoreCase: true));
        var guide = File.ReadAllText(Path.Combine(Root(), "docs", texts["UserGuideFile"]));

        var paths = PlacePath().Matches(guide).Select(m => Plain(m.Groups["path"].Value)).Where(p => !s_windowsPlaces.Contains(p)).ToList();
        paths.ShouldNotBeEmpty();
        paths.SelectMany(p => p.Split('→')).Select(Plain).Where(place => !shown.Contains(place)).ShouldBeEmpty();
    }

    /// <summary>A text without the menu's access key, line breaks and what follows the name: "_Report a bug (GitHub)", "Tracks…".</summary>
    private static string Plain(string text)
        => Extra().Replace(WhiteSpace().Replace(text.Replace("_", string.Empty, StringComparison.Ordinal), " ").Trim(), string.Empty);

    private static Dictionary<string, string> Texts(string languageFile)
        => XDocument.Load(languageFile).Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);

    private static HashSet<string> Values(string text) => [.. Placeholder().Matches(text).Select(m => m.Groups[1].Value)];

    private static IEnumerable<string> Keys(string languageFile)
        => XDocument.Load(languageFile).Root!.Elements("data").Select(d => d.Attribute("name")!.Value);

    private static List<string> LanguageFiles()
    {
        var files = Files("*.resx").ToList();
        files.ShouldNotBeEmpty();
        return files;
    }

    private static IEnumerable<string> Files(string pattern)
        => Directory.EnumerateFiles(Path.Combine(Root(), "src"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"));

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LingoCue.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (LingoCue.slnx) not found.");
    }

    [GeneratedRegex("""(?<![\w:])(?:Text|Content|Header|PlaceholderText|OnContent|OffContent|Title|ToolTip\.Tip|AutomationProperties\.Name)="(?!\{[^}])(?<text>[^"]*)"|StringFormat='(?<text>[^']*)'""")]
    private static partial Regex TextAttribute();

    [GeneratedRegex(@"\p{L}{2,}")]
    private static partial Regex Word();

    /// <summary>"Ctrl+Z", "Shift+← / →".</summary>
    [GeneratedRegex(@"^(?:(?:Ctrl|Shift|Alt)\+[^ ]+(?: / .+)?)$")]
    private static partial Regex Shortcut();

    /// <summary>A comment to the end of the line, unless the slashes are inside a text ("https://…").</summary>
    [GeneratedRegex("""(?<=^(?:[^"]|"[^"]*")*)//.*$""")]
    private static partial Regex Comment();

    [GeneratedRegex(""""["][^"]*[çğıöşüÇĞİÖŞÜâîû][^"]*["]"""")]
    private static partial Regex TurkishText();

    [GeneratedRegex(@"\{(\d+)[:}]")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""new\("[_\p{L}]""")]
    private static partial Regex MenuText();

    [GeneratedRegex("[çğışÇĞİŞ]")]
    private static partial Regex TurkishLetter();

    /// <summary>"**A → B**", also when a line break falls inside.</summary>
    [GeneratedRegex(@"\*\*(?<path>\w[^*]*→[^*]*)\*\*")]
    private static partial Regex PlacePath();

    [GeneratedRegex(@"(?: \([^)]*\))?[…:]?$")]
    private static partial Regex Extra();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@"\b(?:Core)?Strings\.\w+")]
    private static partial Regex Use();
}
