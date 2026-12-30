using Avalonia.Threading;
using LingoCue.App.Services;
using LingoCue.Core.Projects;

namespace LingoCue.App.ViewModels;

/// <summary>The recovery copy of unsaved work, and offering it after a crash.</summary>
public partial class MainViewModel
{
    private readonly RecoveryWriter? _recovery;

    /// <summary>When the project file was last written, as this window knows it.</summary>
    private DateTime? _projectFileTime;

    /// <summary>Closing was confirmed: what is unsaved now was given up.</summary>
    private bool _leaving;

    private void OnRecoveryFailed(object? sender, Exception exception)
        => Dispatcher.UIThread.Post(() => StatusText = Strings.RecoveryNotWritten.With(exception.Message));

    /// <summary>Hands the last recorded state to the background writer, or removes the copy when nothing is unsaved.</summary>
    private void KeepRecoveryCopy(bool urgent = false)
    {
        if (_recovery is null || _leaving || Project is not { } project || _history.Current is not { } state)
        {
            return;
        }

        if (!IsDirty)
        {
            _ = _recovery.ClearAsync();
            return;
        }

        _recovery.Update(new RecoveryState(state, [.. project.AsrRuns], new RecoveryInfo
        {
            DocumentName = DocumentName,
            ProjectPath = ProjectPath,
            ProjectFileTimeUtc = _projectFileTime,
            SavedAt = DateTimeOffset.Now,
            LineCount = project.Tracks.Select(t => t.Cues.Count).DefaultIfEmpty().Max(),
        }, [.. project.UnfinishedRuns]), urgent);
    }

    /// <summary>After a long or paid run: its result is written at once instead of with the next edits.</summary>
    private void KeepResult()
    {
        FlushHistory();
        KeepRecoveryCopy(urgent: true);
    }

    /// <summary>Closing was confirmed: nothing is worth recovering any more. Waits, because the process may end right after.</summary>
    private async Task LeaveAsync()
    {
        _leaving = true;
        if (_recovery is not null)
        {
            await _recovery.ClearAsync();
        }
    }

    /// <summary>The app did not close after all: what is on screen is kept again.</summary>
    private void Stay()
    {
        _leaving = false;
        KeepRecoveryCopy(urgent: true);
    }

    private static DateTime? FileTime(string? path)
        => path is not null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;

    /// <summary>At start-up: asks about work an earlier window left behind. True when some of it was opened.</summary>
    public async Task<bool> OfferRecoveryAsync()
    {
        if (_recovery is null || _dialogs is null)
        {
            return false;
        }

        IReadOnlyList<RecoveryCopy> found;
        try
        {
            found = await Task.Run(_recovery.TakeAbandoned);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogFailed(ex, "recovery");
            return false;
        }

        if (found.Count == 0)
        {
            return false;
        }

        RecoveryCopy? chosen = null;
        try
        {
            chosen = await _dialogs.AskRecoveryAsync(new RecoveryViewModel(found, _dialogs));
        }
        finally
        {
            // Unlocked, so the next start (or another window) can offer them.
            foreach (var copy in found.Where(c => !ReferenceEquals(c, chosen)))
            {
                copy.Dispose();
            }
        }

        return chosen is not null && await RecoverAsync(chosen);
    }

    private async Task<bool> RecoverAsync(RecoveryCopy copy)
    {
        Project project;
        try
        {
            project = await Task.Run(copy.Load);
        }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException)
        {
            copy.Dispose(); // kept: a newer version of the app may read it
            LogFailed(ex, "recovery");
            ErrorText = Strings.RecoveryNotOpened.With(ex.Message);
            return false;
        }

        var (name, path) = (copy.Info.DocumentName, copy.Info.ProjectPath);
        var changedSince = FileTime(path) is { } now && now != copy.Info.ProjectFileTimeUtc;
        await RunBusyAsync(Strings.OpeningTheProject.With(name), async () =>
        {
            // A file that changed since is not this work's file any more: saving asks for a new name.
            SetProject(project, changedSince ? null : path, recovered: true);
            _recovery!.Adopt(copy);
            _projectFileTime = changedSince ? null : copy.Info.ProjectFileTimeUtc;
            await LoadProjectVideoAsync(project);
            RefreshPreview(immediate: true);
            StatusText = Strings.Recovered.With(name);
        });

        if (changedSince && _dialogs is not null)
        {
            await _dialogs.ShowMessageAsync(Strings.RecoveredFileChangedTitle, Strings.RecoveredFileChanged.With(path));
        }

        return true;
    }
}
