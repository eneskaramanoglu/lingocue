using System.ComponentModel;
using System.Diagnostics;
using LingoCue.Core.Platform;

namespace LingoCue.Infrastructure.Platform;

public sealed class AppRestarter(IPlatformInfo platform) : IAppRestarter
{
    public bool StartAgain(string? filePath)
    {
        if (Environment.ProcessPath is not { } executable)
        {
            return false;
        }

        try
        {
            using var process = Process.Start(Command(platform.Platform, executable, filePath));
            return process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// macOS starts apps through <c>open</c>: a program started directly from the bundle does not come to the front.
    /// <c>-n</c> asks for a new copy, because this one is still running.
    /// </summary>
    internal static ProcessStartInfo Command(OsPlatform platform, string executable, string? filePath)
    {
        const string InBundle = ".app/Contents/MacOS/";
        var bundleEnd = platform == OsPlatform.MacOS ? executable.LastIndexOf(InBundle, StringComparison.Ordinal) : -1;
        var start = new ProcessStartInfo(bundleEnd < 0 ? executable : "open") { UseShellExecute = false };
        if (bundleEnd >= 0)
        {
            start.ArgumentList.Add("-n");
            start.ArgumentList.Add(executable[..(bundleEnd + ".app".Length)]);
            if (filePath is not null)
            {
                start.ArgumentList.Add("--args");
            }
        }

        if (filePath is not null)
        {
            start.ArgumentList.Add(filePath);
        }

        return start;
    }
}
