using System.Globalization;
using LingoCue.Core.Resources;
using LingoCue.Core.Settings;
using LingoCue.Infrastructure.Settings;

namespace LingoCue.Core.Tests.Settings;

public sealed class InterfaceLanguageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lingocue-lang-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("System", "tr-TR", "tr-TR")]
    [InlineData("System", "tr-CY", "tr-TR")]
    [InlineData("System", "en-US", "en-US")]  // an English computer keeps its own way of writing dates
    [InlineData("System", "de-DE", "en-GB")]
    [InlineData("System", "", "en-GB")]       // no language known
    [InlineData("tr", "en-US", "tr-TR")]
    [InlineData("en", "tr-TR", "en-GB")]
    [InlineData("xx", "tr-TR", "tr-TR")]      // from a newer version
    [InlineData(null, "tr-TR", "tr-TR")]
    public void The_setting_and_the_computer_choose_the_language(string? setting, string system, string expected)
        => InterfaceLanguage.Resolve(setting, CultureInfo.GetCultureInfo(system)).Name.ShouldBe(expected);

    [Theory]
    [InlineData("en-US", "Subtitles")]
    [InlineData("en-GB", "Subtitles")]
    [InlineData("tr-TR", "Altyazı")]
    public void Texts_follow_the_culture(string culture, string expected)
        => CoreStrings.ResourceManager.GetString(nameof(CoreStrings.Subtitles), CultureInfo.GetCultureInfo(culture)).ShouldBe(expected);

    [Fact]
    public void Only_a_Turkish_computer_starts_with_Turkish_speech()
    {
        AppSettings.ForNewUser(CultureInfo.GetCultureInfo("tr-TR")).Transcription.Language.ShouldBe("tr");
        AppSettings.ForNewUser(CultureInfo.GetCultureInfo("en-GB")).Transcription.Language.ShouldBeNull();
    }

    [Fact]
    public void A_settings_file_from_before_the_language_setting_follows_the_computer_and_keeps_its_speech()
    {
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "theme": "Dark" }""");

        var settings = new JsonSettingsStore(path).Current;

        settings.InterfaceLanguage.ShouldBe(InterfaceLanguage.System);
        settings.Transcription.Language.ShouldBe("tr");
    }
}
