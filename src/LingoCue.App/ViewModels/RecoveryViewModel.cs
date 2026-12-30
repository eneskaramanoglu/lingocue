using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.Services;
using LingoCue.Core.Projects;

namespace LingoCue.App.ViewModels;

/// <summary>One piece of work that can be recovered.</summary>
public sealed class RecoveryRowViewModel(RecoveryCopy copy)
{
    public RecoveryCopy Copy { get; } = copy;

    public string Name => Copy.Info.DocumentName is { Length: > 0 } name ? name : Strings.UntitledProject;

    public string Details => Strings.RecoveryDetails.With(Copy.Info.SavedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), Copy.Info.LineCount);

    /// <summary>Where the user's own file is; null for a project that was never saved.</summary>
    public string? Folder => Path.GetDirectoryName(Copy.Info.ProjectPath);
}

/// <summary>The window that offers unsaved work after a crash.</summary>
public sealed partial class RecoveryViewModel : ViewModelBase
{
    private readonly IDialogService _dialogs;

    public RecoveryViewModel(IEnumerable<RecoveryCopy> copies, IDialogService dialogs)
    {
        _dialogs = dialogs;
        Rows = [.. copies.Select(c => new RecoveryRowViewModel(c))];
        Selected = Rows.FirstOrDefault();
    }

    public ObservableCollection<RecoveryRowViewModel> Rows { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial RecoveryRowViewModel? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    /// <summary>Everything was deleted: there is nothing left to ask.</summary>
    public event EventHandler? Emptied;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Delete()
    {
        if (Selected is not { } row || !await _dialogs.ConfirmAsync(Strings.DeleteRecoveryTitle, Strings.DeleteRecoveryText.With(row.Name), Strings.Delete))
        {
            return;
        }

        row.Copy.Delete();
        Rows.Remove(row);
        Selected = Rows.FirstOrDefault();
        if (Rows.Count == 0)
        {
            Emptied?.Invoke(this, EventArgs.Empty);
        }
    }
}
