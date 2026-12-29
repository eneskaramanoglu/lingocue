using System.Globalization;
using System.Text;

namespace LingoCue.Core.Text;

/// <summary>
/// Matching for the command box: every typed word must occur in the title or its keywords. Case and accents
/// do not matter, so "cevir" finds "Çevir" and "ISTANBUL" finds "İstanbul".
/// </summary>
public static class QuickSearch
{
    /// <summary>Lower case without accents; the four Turkish i letters all become <c>i</c>.</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sb = new StringBuilder(text.Length);
        foreach (var c in TurkishText.ToLower(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c == 'ı' ? 'i' : c);
            }
        }

        // Back to composed form: Hangul was split into its letters too.
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// How well an entry fits, smaller is better; null when it does not match. In order: the title starts with
    /// the query, one of its words does, the title contains it, only the keywords do.
    /// </summary>
    public static int? Score(string query, string title, string? keywords = null)
    {
        var words = Words(query);
        if (words.Length == 0)
        {
            return 0;
        }

        var foldedTitle = Fold(title);
        var foldedKeywords = keywords is null ? string.Empty : Fold(keywords);
        var worst = 0;
        foreach (var word in words)
        {
            var score = Starts(foldedTitle, word) ? 1
                : foldedTitle.Contains(word, StringComparison.Ordinal) ? 2
                : Starts(foldedKeywords, word) ? 3
                : foldedKeywords.Contains(word, StringComparison.Ordinal) ? 4
                : -1;
            if (score < 0)
            {
                return null;
            }

            worst = Math.Max(worst, score);
        }

        return worst == 1 && foldedTitle.StartsWith(words[0], StringComparison.Ordinal) ? 0 : worst;
    }

    /// <summary>All words of the query occur in the text.</summary>
    public static bool Contains(string query, string text)
    {
        var words = Words(query);
        if (words.Length == 0)
        {
            return false;
        }

        var folded = Fold(text);
        return words.All(w => folded.Contains(w, StringComparison.Ordinal));
    }

    private static string[] Words(string query) => Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>A word of <paramref name="text"/> starts with <paramref name="word"/>.</summary>
    private static bool Starts(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            if (at == 0 || !char.IsLetterOrDigit(text[at - 1]))
            {
                return true;
            }
        }

        return false;
    }
}
