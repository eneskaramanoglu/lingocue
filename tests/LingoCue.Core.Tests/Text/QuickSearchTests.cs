using LingoCue.Core.Text;

namespace LingoCue.Core.Tests.Text;

public class QuickSearchTests
{
    [Theory]
    [InlineData("Çevir…", "cevir…")]
    [InlineData("İSTANBUL", "istanbul")]
    [InlineData("ILIK ışık", "ilik isik")]
    [InlineData("Gölge", "golge")]
    [InlineData("안녕", "안녕")]
    public void Folding_drops_case_and_accents(string text, string expected) => QuickSearch.Fold(text).ShouldBe(expected);

    [Theory]
    [InlineData("çevir", "Çevir…", null, 0)]
    [InlineData("cev", "Çevir…", null, 0)]
    [InlineData("kaydet", "Farklı kaydet…", null, 1)]
    [InlineData("lığ", "Kontur kalınlığı", null, 2)]
    [InlineData("tercüme", "Çevir…", "çeviri tercüme", 3)]
    [InlineData("cüme", "Çevir…", "çeviri tercüme", 4)]
    [InlineData("kontur renk", "Kontur rengi", "kenarlık renk", 3)]
    public void Closer_matches_score_lower(string query, string title, string? keywords, int expected)
        => QuickSearch.Score(query, title, keywords).ShouldBe(expected);

    [Fact]
    public void Every_word_must_match() => QuickSearch.Score("çevir elma", "Çevir…", "tercüme").ShouldBeNull();

    [Fact]
    public void An_empty_query_matches_everything() => QuickSearch.Score("  ", "Çevir…").ShouldBe(0);

    [Fact]
    public void Contains_needs_a_query_and_all_its_words()
    {
        QuickSearch.Contains("her satir", "Her satır yerinde").ShouldBeTrue();
        QuickSearch.Contains("satir her", "Her satır yerinde").ShouldBeTrue();
        QuickSearch.Contains("satir yok", "Her satır yerinde").ShouldBeFalse();
        QuickSearch.Contains(" ", "Her satır yerinde").ShouldBeFalse();
    }
}
