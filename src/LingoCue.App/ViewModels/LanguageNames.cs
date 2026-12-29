using Avalonia.Data.Converters;
using LingoCue.Core.Text;

namespace LingoCue.App.ViewModels;

/// <summary>
/// Languages named in the language of the app ("Korean", "Korece"). <see cref="LanguageCodes.DisplayName"/> names
/// them in themselves, which is for the viewer of a finished video.
/// </summary>
public static class LanguageNames
{
    /// <summary>For lists of codes; "auto" is automatic detection.</summary>
    public static IValueConverter Converter { get; } = new FuncValueConverter<string?, string?>(
        code => code == TranscribeDialogViewModel.AutoCode ? Strings.DetectAutomatically : code is null ? null : Of(code));

    public static string Of(string code) => LanguageCodes.Primary(code) switch
    {
        "tr" => Strings.Turkish,
        "en" => Strings.English,
        "ko" => Strings.Korean,
        "de" => Strings.German,
        "fr" => Strings.French,
        "es" => Strings.Spanish,
        "ar" => Strings.Arabic,
        "ru" => Strings.Russian,
        "ja" => Strings.Japanese,
        "it" => Strings.Italian,
        "az" => Strings.Azerbaijani,
        _ => LanguageCodes.DisplayName(code),
    };
}
