using LingoCue.App.ViewModels;
using LingoCue.Core.Projects;

namespace LingoCue.App.Tests;

public class LanguageDefaultsTests
{
    [Theory]
    [InlineData("auto", null)]  // the preference "detect automatically"
    [InlineData("en", "en")]
    [InlineData(null, "tr")]    // nothing chosen: what the project says
    [InlineData("tr+en", "tr+en")]
    public void The_transcribe_window_starts_with_the_preferred_language(string? preferred, string? expected)
        => new TranscribeDialogViewModel([], new Project(), TimeSpan.FromMinutes(1), lastLanguage: preferred).EffectiveLanguage.ShouldBe(expected);

    [Theory]
    [InlineData("ko", "Korece")]
    [InlineData("en-US", "İngilizce")]
    [InlineData("auto", "Otomatik algıla")]
    [InlineData(null, null)]
    public void Languages_are_named_in_the_language_of_the_app(string? code, string? name)
        => LanguageNames.Converter.Convert(code, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture).ShouldBe(name);
}
