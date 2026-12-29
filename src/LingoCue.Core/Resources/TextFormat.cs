using System.Globalization;
using System.Text.RegularExpressions;

namespace LingoCue.Core.Resources;

/// <summary>
/// Fills in the texts of the language files. Besides the usual <c>{0}</c> and <c>{0:N1}</c> a text can choose
/// between two words by a number: <c>{0} {0|line|lines}</c> gives "1 line" and "3 lines".
/// </summary>
public static partial class TextFormat
{
    /// <summary>The text with its values, numbers and dates written the way of the current culture.</summary>
    public static string With(this string text, params ReadOnlySpan<object?> values) => With(text, CultureInfo.CurrentCulture, values);

    public static string With(this string text, IFormatProvider culture, params ReadOnlySpan<object?> values)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Format(culture, text.Contains('|', StringComparison.Ordinal) ? ChooseWords(text, values) : text, values);
    }

    private static string ChooseWords(string text, ReadOnlySpan<object?> values)
    {
        // A span cannot go into the Replace callback, so the words are chosen one match at a time.
        for (var match = Choice().Match(text); match.Success; match = Choice().Match(text))
        {
            var number = Convert.ToDouble(values[int.Parse(match.Groups["index"].ValueSpan, CultureInfo.InvariantCulture)], CultureInfo.InvariantCulture);
            text = string.Concat(text.AsSpan(0, match.Index), match.Groups[number == 1 ? "one" : "many"].ValueSpan, text.AsSpan(match.Index + match.Length));
        }

        return text;
    }

    [GeneratedRegex(@"\{(?<index>\d+)\|(?<one>[^|{}]*)\|(?<many>[^|{}]*)\}")]
    private static partial Regex Choice();
}
