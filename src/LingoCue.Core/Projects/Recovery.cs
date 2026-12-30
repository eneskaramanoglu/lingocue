using System.Text.Json;
using LingoCue.Core.Formats;

namespace LingoCue.Core.Projects;

/// <summary>What a recovery copy says about itself, so it can be offered without reading the whole project.</summary>
public sealed record RecoveryInfo
{
    /// <summary>The name the title bar showed.</summary>
    public string DocumentName { get; init; } = string.Empty;

    /// <summary>The user's own file; null when the project was never saved.</summary>
    public string? ProjectPath { get; init; }

    /// <summary>When that file was last written, as far as this work knows. Another time means somebody changed it since.</summary>
    public DateTime? ProjectFileTimeUtc { get; init; }

    public DateTimeOffset SavedAt { get; init; }

    public int LineCount { get; init; }
}

/// <param name="ProjectJson">The project without its recognition runs, as <see cref="ProjectHistory.Current"/> has it.</param>
/// <param name="Runs">The recognition runs: the largest part, written only when one was added.</param>
/// <param name="Unfinished">Finished parts of runs that are still going or were stopped.</param>
public sealed record RecoveryState(string ProjectJson, IReadOnlyList<AsrRun> Runs, RecoveryInfo Info, IReadOnlyList<UnfinishedRun> Unfinished);

/// <summary>
/// Copies of unsaved work, one folder for each open window. A folder is locked while its window lives, so
/// an unlocked one belongs to a window that ended without saving. The user's own file is never written here.
/// </summary>
public sealed class RecoveryStore(string root)
{
    /// <summary>A folder without a project may belong to a window that is just starting; only old ones are removed.</summary>
    private static readonly TimeSpan s_leftoverAge = TimeSpan.FromDays(1);

    public RecoveryCopy Create()
    {
        var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return RecoveryCopy.TryTake(folder) ?? throw new IOException($"The new folder {folder} is in use.");
    }

    /// <summary>
    /// Work left behind by windows that crashed, newest first. The copies are locked for the caller:
    /// dispose the ones that stay for later, so no second window can offer them at the same time.
    /// </summary>
    public IReadOnlyList<RecoveryCopy> TakeAbandoned()
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        var found = new List<RecoveryCopy>();
        foreach (var folder in Directory.EnumerateDirectories(root).ToList())
        {
            if (RecoveryCopy.TryTake(folder) is not { } copy)
            {
                continue;
            }

            if (copy.HasProject)
            {
                found.Add(copy);
            }
            else if (DateTime.UtcNow - Directory.GetCreationTimeUtc(folder) > s_leftoverAge)
            {
                copy.Delete();
            }
            else
            {
                copy.Dispose();
            }
        }

        return [.. found.OrderByDescending(c => c.Info.SavedAt)];
    }
}

/// <summary>One locked recovery folder. Disposing it unlocks the folder and keeps the work.</summary>
public sealed class RecoveryCopy : IDisposable
{
    private readonly string _folder;
    private readonly FileStream _lock;
    private int _runsWritten;
    private IReadOnlyList<UnfinishedRun> _unfinishedWritten = [];

    private RecoveryCopy(string folder, FileStream heldLock)
    {
        _folder = folder;
        _lock = heldLock;
        Info = ReadInfo();
    }

    public RecoveryInfo Info { get; private set; }

    public bool HasProject => File.Exists(ProjectFile);

    private string ProjectFile => Path.Combine(_folder, "project.json");

    private string RunsFile => Path.Combine(_folder, "runs.json");

    private string UnfinishedFile => Path.Combine(_folder, "unfinished.json");

    private string InfoFile => Path.Combine(_folder, "info.json");

    /// <summary>Null when another window holds the folder.</summary>
    internal static RecoveryCopy? TryTake(string folder)
    {
        FileStream? held = null;
        try
        {
            // The system releases the lock when the process ends, however it ends.
            held = new FileStream(Path.Combine(folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new RecoveryCopy(folder, held);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            held?.Dispose();
            return null;
        }
    }

    public async Task WriteAsync(RecoveryState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        // The runs first: a project that names lines of a run must never be there without it.
        if (state.Runs.Count != _runsWritten)
        {
            await AtomicFile.WriteAllTextAsync(RunsFile, JsonSerializer.Serialize(state.Runs, ProjectSerializer.Options), cancellationToken).ConfigureAwait(false);
            _runsWritten = state.Runs.Count;
        }

        if (!state.Unfinished.SequenceEqual(_unfinishedWritten, ReferenceEqualityComparer.Instance))
        {
            await AtomicFile.WriteAllTextAsync(UnfinishedFile, JsonSerializer.Serialize(state.Unfinished, ProjectSerializer.Options), cancellationToken).ConfigureAwait(false);
            _unfinishedWritten = state.Unfinished;
        }

        await AtomicFile.WriteAllTextAsync(ProjectFile, state.ProjectJson, cancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(InfoFile, JsonSerializer.Serialize(state.Info, ProjectSerializer.Options), cancellationToken).ConfigureAwait(false);
        Info = state.Info;
    }

    /// <exception cref="ProjectFormatException">The copy is damaged or from a newer version.</exception>
    public Project Load()
    {
        var project = ProjectSerializer.Deserialize(File.ReadAllText(ProjectFile));
        project.AsrRuns.AddRange(ReadList<AsrRun>(RunsFile));
        project.UnfinishedRuns.AddRange(ReadList<UnfinishedRun>(UnfinishedFile));
        _runsWritten = project.AsrRuns.Count;
        _unfinishedWritten = [.. project.UnfinishedRuns];
        return project;
    }

    /// <summary>Empty when the file is damaged: the lines matter more than the recognition cache behind them.</summary>
    private static List<T> ReadList<T>(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), ProjectSerializer.Options) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Removes the work for good.</summary>
    public void Delete()
    {
        // While the folder is still locked, so another window never sees half of it.
        foreach (var file in (string[])[ProjectFile, RunsFile, UnfinishedFile, InfoFile])
        {
            File.Delete(file);
        }

        Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An empty folder is left; TakeAbandoned removes it later.
        }
    }

    public void Dispose() => _lock.Dispose();

    private RecoveryInfo ReadInfo()
    {
        try
        {
            if (File.Exists(InfoFile) && JsonSerializer.Deserialize<RecoveryInfo>(File.ReadAllText(InfoFile), ProjectSerializer.Options) is { } info)
            {
                return info;
            }
        }
        catch (JsonException)
        {
            // Offered with what the file system knows.
        }

        return new RecoveryInfo { SavedAt = HasProject ? new DateTimeOffset(File.GetLastWriteTimeUtc(ProjectFile)) : default };
    }
}
