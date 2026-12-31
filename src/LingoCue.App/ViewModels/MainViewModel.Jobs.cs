namespace LingoCue.App.ViewModels;

/// <summary>The one long job at a time: a transcription, correction or translation. It can be canceled.</summary>
public partial class MainViewModel
{
    /// <summary>A local model may finish a step before it notices the cancel; closing does not wait longer than this.</summary>
    private static readonly TimeSpan s_stopPatience = TimeSpan.FromSeconds(5);

    private CancellationTokenSource? _jobCts;
    private TaskCompletionSource _jobEnded = new();

    private void BeginJob(CancellationTokenSource cancel)
    {
        _jobEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IsBusy = true;
        CanCancel = true;
        Progress = 0;
        ErrorText = null;
        _jobCts = cancel;
    }

    /// <summary>Call it when the result is in the project: closing goes on from here.</summary>
    private void EndJob()
    {
        _jobCts = null;
        CanCancel = false;
        IsBusy = false;
        Progress = 0;
        _jobEnded.TrySetResult();
    }

    /// <summary>Cancels the job and waits until the parts it had finished are in the project.</summary>
    private async Task StopJobAsync()
    {
        _jobCts?.Cancel();
        try
        {
            await _jobEnded.Task.WaitAsync(s_stopPatience);
        }
        catch (TimeoutException)
        {
            // Finished parts of a transcription are in the project already.
        }
    }
}
