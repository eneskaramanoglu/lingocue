using System.Globalization;
using LingoCue.Core.Settings;

namespace LingoCue.App.Services;

/// <summary>Sets the language of the texts, and the way numbers and dates are written, for the whole app.</summary>
internal static class InterfaceCulture
{
    /// <summary>The computer's own language, read before the app chooses one.</summary>
    public static CultureInfo System { get; } = CultureInfo.CurrentUICulture;

    /// <summary>Must run before the first text is read: views and lists read theirs once.</summary>
    public static void Apply(string? setting)
    {
        var culture = InterfaceLanguage.Resolve(setting, System);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>True when the setting stands for another language than the one on screen.</summary>
    public static bool NeedsRestart(string? setting)
        => InterfaceLanguage.Resolve(setting, System).TwoLetterISOLanguageName != CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
