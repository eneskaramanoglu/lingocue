using System.Globalization;

namespace LingoCue.Core.Text;

public static class LanguageCodes
{
    // ISO 639-2/B, the form MP4 and Matroska players expect (e.g. "ger", not "deu").
    private static readonly Dictionary<string, string> s_bibliographic = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr"] = "tur", ["en"] = "eng", ["de"] = "ger", ["fr"] = "fre", ["es"] = "spa", ["it"] = "ita",
        ["pt"] = "por", ["ru"] = "rus", ["ar"] = "ara", ["fa"] = "per", ["nl"] = "dut", ["zh"] = "chi",
        ["ja"] = "jpn", ["ko"] = "kor", ["el"] = "gre", ["az"] = "aze", ["ku"] = "kur", ["uk"] = "ukr",
    };

    /// <summary>The primary subtag in lower case: <c>en-US</c> → <c>en</c>; empty for null or blank.</summary>
    public static string Primary(string? language)
        => string.IsNullOrWhiteSpace(language) ? string.Empty : language.Trim().Split('-', '_')[0].ToLowerInvariant();

    /// <summary>Short badge for a language in lists: <c>TR</c>, <c>EN</c>, <c>KO</c>.</summary>
    public static string Badge(string? language) => Primary(language).ToUpperInvariant();

    /// <summary>
    /// BCP 47 tag (<c>tr</c>, <c>en-US</c>) → ISO 639-2 code for container metadata; <c>und</c> when unknown.
    /// </summary>
    public static string ToIso6392(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return "und";
        }

        var primary = language.Split('-', '_')[0];
        if (s_bibliographic.TryGetValue(primary, out var code))
        {
            return code;
        }

        try
        {
            var three = CultureInfo.GetCultureInfo(primary).ThreeLetterISOLanguageName;
            return three.Length == 3 && three != "ivl" ? three : "und";
        }
        catch (CultureNotFoundException)
        {
            return "und";
        }
    }

    /// <summary>Culture for upper and lower case in subtitles of a language; Turkish rules for <c>tr</c> (i → İ) and when none is given.</summary>
    public static CultureInfo CultureFor(string? language)
    {
        if (string.IsNullOrWhiteSpace(language) || language.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
        {
            return TurkishText.Culture;
        }

        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return TurkishText.Culture;
        }
    }

    /// <summary>Human name for a track title in the viewer's player (Turkish UI names for common languages).</summary>
    public static string DisplayName(string? language) => language?.Split('-', '_')[0].ToLowerInvariant() switch
    {
        "tr" => "Türkçe",
        "en" => "English",
        "de" => "Deutsch",
        "fr" => "Français",
        "es" => "Español",
        "ar" => "العربية",
        "ru" => "Русский",
        "ko" => "한국어",
        "ja" => "日本語",
        "it" => "Italiano",
        "az" => "Azərbaycanca",
        null or "" => CoreStrings.Subtitles,
        var other => other,
    };
}
