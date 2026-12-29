namespace LingoCue.Core.Platform;

/// <summary>Starts the app again, for settings that are read once at start-up.</summary>
public interface IAppRestarter
{
    /// <summary>Starts a second copy that opens <paramref name="filePath"/>; the caller then closes this one.</summary>
    /// <returns>False when the system did not start it; this copy should then stay open.</returns>
    bool StartAgain(string? filePath);
}
