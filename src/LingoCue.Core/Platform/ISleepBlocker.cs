namespace LingoCue.Core.Platform;

/// <summary>Keeps the computer from idle sleep while long work (transcription, LLM passes, renders) runs.</summary>
public interface ISleepBlocker
{
    /// <summary>Prevents idle system sleep until the returned handle is disposed. The display may still turn off.</summary>
    IDisposable Prevent(string reason);
}
