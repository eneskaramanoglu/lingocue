using System.ComponentModel;
using System.Diagnostics;
using LingoCue.Core.Platform;

namespace LingoCue.Infrastructure.Platform;

/// <summary>
/// macOS: runs <c>caffeinate -i -w &lt;pid&gt;</c> for as long as the hold lasts. It prevents idle
/// system sleep (the display may still turn off) and ends by itself if LingoCue exits or crashes.
/// Without it a Mac set to sleep after a minute idle stops Whisper and Ollama mid-run.
/// Other platforms: no hold yet.
/// </summary>
public sealed class SleepBlocker(IPlatformInfo platform) : ISleepBlocker
{
    public IDisposable Prevent(string reason)
    {
        if (platform.Platform != OsPlatform.MacOS)
        {
            return Hold.None;
        }

        var start = new ProcessStartInfo("/usr/bin/caffeinate") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-i");
        start.ArgumentList.Add("-w");
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        try
        {
            return Process.Start(start) is { } process ? new Hold(process) : Hold.None;
        }
        catch (Win32Exception)
        {
            return Hold.None; // caffeinate missing: work goes on, the Mac may sleep
        }
    }

    private sealed class Hold(Process? process) : IDisposable
    {
        public static readonly Hold None = new(null);

        public void Dispose()
        {
            if (process is null)
            {
                return;
            }

            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}
