using LingoCue.Core.Projects;
using Microsoft.Extensions.Logging;

namespace LingoCue.App.Services;

/// <summary>
/// Keeps this window's recovery copy up to date in the background. Edits are gathered for a few seconds, so
/// typing does not write a file for every key; results of long or paid runs are written at once.
/// </summary>
public sealed partial class RecoveryWriter(RecoveryStore store, ILogger<RecoveryWriter> logger, TimeSpan? interval = null) : IDisposable
{
    private const int RemoveAttempts = 8;
    private static readonly TimeSpan s_removePause = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_exitPatience = TimeSpan.FromSeconds(3);

    private readonly TimeSpan _interval = interval ?? TimeSpan.FromSeconds(5);
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _io = new(1, 1);
    private readonly SemaphoreSlim _hurry = new(0, 1);
    private RecoveryState? _next;
    private RecoveryCopy? _copy;
    private Task _clearing = Task.CompletedTask;
    private int _generation;
    private bool _running;
    private int _failures;
    private bool _disposed;

    /// <summary>
    /// The copy could not be written (e.g. the disk is full). Raised once until a write works again; on a worker thread.
    /// One failure alone is not reported: a virus scanner can hold a file for a moment, and the next try succeeds.
    /// </summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>Work left behind by windows that ended without saving; see <see cref="RecoveryStore.TakeAbandoned"/>.</summary>
    public IReadOnlyList<RecoveryCopy> TakeAbandoned() => store.TakeAbandoned();

    public void Update(RecoveryState state, bool urgent = false)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _next = state;
            if (urgent && _hurry.CurrentCount == 0)
            {
                _hurry.Release();
            }

            if (!_running)
            {
                _running = true;
                _ = Task.Run(WorkAsync);
            }
        }
    }

    /// <summary>The work was saved or given up: removes the copy.</summary>
    public Task ClearAsync()
    {
        lock (_gate)
        {
            _generation++;
            _next = null;
            var (old, earlier) = (_copy, _clearing);
            _copy = null;
            return _clearing = Task.Run(async () =>
            {
                await earlier.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await RemoveAsync(old).ConfigureAwait(false);
            });
        }
    }

    /// <summary>Goes on with a recovered copy: it is this window's from now on and stays until the work is saved.</summary>
    public void Adopt(RecoveryCopy copy)
    {
        lock (_gate)
        {
            _generation++;
            _next = null;
            _copy?.Dispose(); // kept for the next start
            _copy = copy;
        }
    }

    /// <summary>Writes what is waiting before the process ends. Blocks for a moment.</summary>
    public void WriteNow()
    {
        Task.Run(async () =>
        {
            RecoveryState? state;
            int generation;
            lock (_gate)
            {
                (state, generation) = (_next, _generation);
                _next = null;
            }

            await WriteAsync(state, generation).ConfigureAwait(false);
        }).Wait(s_exitPatience);
    }

    /// <summary>Unlocks the copy. Work that was neither saved nor given up stays and is offered at the next start.</summary>
    public void Dispose()
    {
        WriteNow();
        Task clearing;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            clearing = _clearing;
        }

        clearing.Wait(s_exitPatience);
        lock (_gate)
        {
            _copy?.Dispose();
            _copy = null;
        }
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            await _hurry.WaitAsync(_interval).ConfigureAwait(false);

            RecoveryState state;
            int generation;
            lock (_gate)
            {
                if (_next is null || _disposed)
                {
                    _running = false;
                    return;
                }

                (state, generation) = (_next, _generation);
                _next = null;
            }

            if (!await WriteAsync(state, generation).ConfigureAwait(false))
            {
                lock (_gate)
                {
                    if (generation == _generation)
                    {
                        _next ??= state; // tried again after the next pause
                    }
                }
            }
        }
    }

    /// <param name="state">Null only waits for a write that is under way.</param>
    /// <param name="generation">Work that was saved or replaced since then is not written any more.</param>
    /// <returns>False when the copy is not on the disk and should be.</returns>
    private async Task<bool> WriteAsync(RecoveryState? state, int generation)
    {
        await _io.WaitAsync().ConfigureAwait(false);
        try
        {
            if (state is null || CopyFor(generation) is not { } copy)
            {
                return true;
            }

            await copy.WriteAsync(state).ConfigureAwait(false);
            _failures = 0;
            return true;
        }
#pragma warning disable CA1031 // Whatever went wrong with one copy must not stop the later ones; the first failure is reported.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (++_failures == 2)
            {
                LogFailed(ex);
                Failed?.Invoke(this, ex);
            }

            return false;
        }
        finally
        {
            _io.Release();
        }
    }

    private RecoveryCopy? CopyFor(int generation)
    {
        lock (_gate)
        {
            if (_disposed || generation != _generation)
            {
                return null;
            }

            if (_copy is not null)
            {
                return _copy;
            }
        }

        var created = store.Create(); // not under the gate: the UI thread takes it too
        lock (_gate)
        {
            if (!_disposed && generation == _generation)
            {
                return _copy = created;
            }
        }

        created.Delete();
        return null;
    }

    /// <param name="copy">Null only waits for a write that is under way: it removes a copy it was still making.</param>
    private async Task RemoveAsync(RecoveryCopy? copy)
    {
        await _io.WaitAsync().ConfigureAwait(false);
        try
        {
            if (copy is null)
            {
                return;
            }

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    copy.Delete();
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == RemoveAttempts)
                    {
                        LogNotRemoved(ex);
                        copy.Dispose();
                        return;
                    }
                }

                // Left behind, saved work would be offered at the next start as if it had been lost.
                await Task.Delay(s_removePause).ConfigureAwait(false);
            }
        }
        finally
        {
            _io.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recovery copy could not be written")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recovery copy could not be removed")]
    private partial void LogNotRemoved(Exception exception);
}
