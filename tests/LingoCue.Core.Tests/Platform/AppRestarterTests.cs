using LingoCue.Core.Platform;
using LingoCue.Infrastructure.Platform;

namespace LingoCue.Core.Tests.Platform;

public class AppRestarterTests
{
    [Fact]
    public void Windows_starts_the_program_with_the_open_file()
    {
        var start = AppRestarter.Command(OsPlatform.Windows, @"C:\Apps\LingoCue\LingoCue.exe", @"C:\My videos\film.lingocue");

        start.FileName.ShouldBe(@"C:\Apps\LingoCue\LingoCue.exe");
        start.ArgumentList.ShouldBe([@"C:\My videos\film.lingocue"]);
    }

    [Fact]
    public void A_mac_app_is_opened_as_a_new_copy()
    {
        var start = AppRestarter.Command(OsPlatform.MacOS, "/Applications/LingoCue.app/Contents/MacOS/LingoCue", "/Users/a/film.lingocue");

        start.FileName.ShouldBe("open");
        start.ArgumentList.ShouldBe(["-n", "/Applications/LingoCue.app", "--args", "/Users/a/film.lingocue"]);
    }

    [Fact]
    public void Without_a_file_nothing_is_passed_on()
    {
        AppRestarter.Command(OsPlatform.MacOS, "/Applications/LingoCue.app/Contents/MacOS/LingoCue", null).ArgumentList.ShouldBe(["-n", "/Applications/LingoCue.app"]);
        AppRestarter.Command(OsPlatform.MacOS, "/src/bin/Debug/LingoCue", null).FileName.ShouldBe("/src/bin/Debug/LingoCue"); // a development build has no bundle
    }
}
