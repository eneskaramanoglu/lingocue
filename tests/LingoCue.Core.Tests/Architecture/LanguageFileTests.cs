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

    private static IEnumerable<string> Keys(string languageFile)
        => XDocument.Load(languageFile).Root!.Elements("data").Select(d => d.Attribute("name")!.Value);

    private static List<string> LanguageFiles()
    {
        var files = Files("*.resx").ToList();
        files.ShouldNotBeEmpty();
        return files;
    }

    private static IEnumerable<string> Files(string pattern)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LingoCue.slnx")))
        {
            dir = dir.Parent;
        }

        var src = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Repository root (LingoCue.slnx) not found."), "src");
        return Directory.EnumerateFiles(src, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"));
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

    [GeneratedRegex(@"\b(?:Core)?Strings\.\w+")]
    private static partial Regex Use();
}
