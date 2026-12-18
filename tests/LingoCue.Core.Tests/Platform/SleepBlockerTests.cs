using System.Diagnostics;
using LingoCue.Core.Platform;
using LingoCue.Infrastructure.Platform;

namespace LingoCue.Core.Tests.Platform;

public class SleepBlockerTests
{
    [Fact]
    public async Task On_macOS_a_hold_prevents_idle_sleep_until_disposed()
    {
        var platform = new PlatformInfo();
        if (platform.Platform != OsPlatform.MacOS)
        {
            Assert.Skip("caffeinate-based hold is macOS only.");
        }

        var ct = TestContext.Current.CancellationToken;
        var pid = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var blocker = new SleepBlocker(platform);

        using (blocker.Prevent("test"))
        {
            await Task.Delay(500, ct);
            (await Assertions(ct)).ShouldContain($"on behalf of Process ID {pid}");
        }

        await Task.Delay(500, ct);
        (await Assertions(ct)).ShouldNotContain($"on behalf of Process ID {pid}");
    }

    private static async Task<string> Assertions(CancellationToken ct)
    {
        using var pmset = Process.Start(new ProcessStartInfo("/usr/bin/pmset", "-g assertions") { RedirectStandardOutput = true })!;
        var text = await pmset.StandardOutput.ReadToEndAsync(ct);
        await pmset.WaitForExitAsync(ct);
        return text;
    }
}
