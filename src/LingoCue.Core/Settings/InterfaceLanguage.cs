using System.Globalization;

namespace LingoCue.Core.Settings;

/// <summary>
/// The language the app speaks (<see cref="AppSettings.InterfaceLanguage"/>). It has nothing to do with the
/// language of the subtitles, which decides casing, line breaks and prompts.
/// </summary>
public static class InterfaceLanguage
{
    public const string System = "System";
    public const string Turkish = "tr";
    public const string English = "en";

    /// <summary>
    /// "System" is Turkish on a Turkish computer and English on any other. The result also writes numbers and
    /// dates: an English computer keeps its own way (US or British), others get day/month/year.
    /// </summary>
    public static CultureInfo Resolve(string? setting, CultureInfo system)
    {
        ArgumentNullException.ThrowIfNull(system);
        var language = setting is Turkish or English
            ? setting
            : IsTurkish(system) ? Turkish : English;

        return language == Turkish ? CultureInfo.GetCultureInfo("tr-TR")
            : system.TwoLetterISOLanguageName == English ? system
            : CultureInfo.GetCultureInfo("en-GB");
    }

    public static bool IsTurkish(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return culture.TwoLetterISOLanguageName == Turkish;
    }
}
