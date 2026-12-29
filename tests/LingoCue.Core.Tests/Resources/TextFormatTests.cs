using System.Globalization;
using LingoCue.Core.Resources;

namespace LingoCue.Core.Tests.Resources;

public class TextFormatTests
{
    private static readonly CultureInfo s_english = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData(1, "1 line")]
    [InlineData(0, "0 lines")]
    [InlineData(1200, "1,200 lines")]
    public void A_number_chooses_the_word(int count, string expected)
        => "{0:N0} {0|line|lines}".With(s_english, count).ShouldBe(expected);

    [Fact]
    public void Each_choice_follows_its_own_number()
        => "{0} {0|error|errors} · {1} {1|warning|warnings}".With(s_english, 1, 2).ShouldBe("1 error · 2 warnings");

    [Fact]
    public void Numbers_are_written_the_way_of_the_culture()
        => "~{0:0.0} GB".With(CultureInfo.GetCultureInfo("tr-TR"), 1.5).ShouldBe("~1,5 GB");

    [Fact]
    public void Values_are_not_read_as_text_to_fill_in()
        => "{0|one|many}: {1}".With(s_english, 1, "a {0|b|c} {2}").ShouldBe("one: a {0|b|c} {2}");

    [Fact]
    public void A_text_without_a_translation_falls_back_to_Turkish()
        => CoreStrings.ResourceManager.GetString(nameof(CoreStrings.EmptyLine), CultureInfo.GetCultureInfo("fr")).ShouldBe("Boş satır");
}
