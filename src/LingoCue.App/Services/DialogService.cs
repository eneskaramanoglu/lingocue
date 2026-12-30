using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;
using LingoCue.Core.Projects;

namespace LingoCue.App.Services;

public enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel,
}

public enum ImportMode
{
    AddTrack,
    Replace,
    Cancel,
}

public interface IDialogService
{
    /// <summary>A subtitle file is imported into a project that already has lines.</summary>
    Task<ImportMode> AskImportModeAsync(string fileName, string trackName, int existingLines);

    /// <summary>The tracks window (rename, language, order, duplicate, delete, timing sync).</summary>
    Task ShowTracksAsync(TracksViewModel viewModel);

    Task<UnsavedChangesChoice> AskUnsavedChangesAsync(string documentName);

    Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null);

    Task<TranscribeOptions?> AskTranscribeOptionsAsync(TranscribeDialogViewModel viewModel);

    /// <summary>Returns true when the settings were saved.</summary>
    Task<bool> ShowSettingsAsync(SettingsViewModel viewModel);

    /// <summary>Returns true when the glossary or context changed.</summary>
    Task<bool> EditGlossaryAsync(GlossaryViewModel viewModel);

    Task<CorrectOptions?> AskCorrectOptionsAsync(CorrectDialogViewModel viewModel);

    Task<TranslateOptions?> AskTranslateOptionsAsync(TranslateDialogViewModel viewModel);

    Task<ExportChoice?> AskExportAsync(ExportDialogViewModel viewModel);

    /// <summary>Asks for a short text (e.g. a template name); null when cancelled or empty.</summary>
    Task<string?> AskTextAsync(string title, string message, string initial, string confirmText);

    Task ShowMessageAsync(string title, string message);

    /// <summary>Unsaved work was found at start-up. The copy to open, or null for later.</summary>
    Task<RecoveryCopy?> AskRecoveryAsync(RecoveryViewModel viewModel);
}

/// <summary>Small modal dialogs built in code (Avalonia has no built-in message box).</summary>
internal sealed class DialogService : IDialogService
{
    public async Task<TranscribeOptions?> AskTranscribeOptionsAsync(TranscribeDialogViewModel viewModel)
        => Owner() is { } owner
            ? await new TranscribeDialog { DataContext = viewModel }.ShowDialog<TranscribeOptions?>(owner)
            : null;

    public async Task<bool> ShowSettingsAsync(SettingsViewModel viewModel)
        => Owner() is { } owner && await new SettingsDialog { DataContext = viewModel }.ShowDialog<bool>(owner);

    public async Task<bool> EditGlossaryAsync(GlossaryViewModel viewModel)
        => Owner() is { } owner && await new GlossaryDialog { DataContext = viewModel }.ShowDialog<bool>(owner);

    public async Task<CorrectOptions?> AskCorrectOptionsAsync(CorrectDialogViewModel viewModel)
        => Owner() is { } owner
            ? await new CorrectDialog { DataContext = viewModel }.ShowDialog<CorrectOptions?>(owner)
            : null;

    public async Task<RecoveryCopy?> AskRecoveryAsync(RecoveryViewModel viewModel)
        => Owner() is { } owner ? await new RecoveryDialog(viewModel).ShowDialog<RecoveryCopy?>(owner) : null;

    public Task<ImportMode> AskImportModeAsync(string fileName, string trackName, int existingLines)
        => ShowAsync(
            Strings.ImportSubtitles,
            Strings.AddSubtitleQuestion.With(fileName, trackName, existingLines),
            ImportMode.Cancel,
            (Strings.AddAsANewTrack, ImportMode.AddTrack, true),
            (Strings.ReplaceTheCurrentTrack, ImportMode.Replace, false),
            (Strings.Cancel, ImportMode.Cancel, false));

    public async Task ShowTracksAsync(TracksViewModel viewModel)
    {
        if (Owner() is { } owner)
        {
            await new TracksDialog { DataContext = viewModel }.ShowDialog(owner);
        }
    }

    public async Task<TranslateOptions?> AskTranslateOptionsAsync(TranslateDialogViewModel viewModel)
        => Owner() is { } owner
            ? await new TranslateDialog { DataContext = viewModel }.ShowDialog<TranslateOptions?>(owner)
            : null;

    public async Task<ExportChoice?> AskExportAsync(ExportDialogViewModel viewModel)
        => Owner() is { } owner
            ? await new ExportDialog { DataContext = viewModel }.ShowDialog<ExportChoice?>(owner)
            : null;

    public async Task<string?> AskTextAsync(string title, string message, string initial, string confirmText)
    {
        if (Owner() is not { } owner)
        {
            return null;
        }

        var dialog = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var box = new TextBox { Text = initial };
        var ok = new Button { Content = confirmText, IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Classes.Add("accent");
        var cancel = new Button { Content = Strings.Cancel, IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => dialog.Close(box.Text);
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                box,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
        dialog.Opened += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };

        var result = await dialog.ShowDialog<string?>(owner);
        return string.IsNullOrWhiteSpace(result) ? null : result.Trim();
    }

    public Task ShowMessageAsync(string title, string message)
        => ShowAsync(title, message, true, (Strings.OK, true, true));

    private static Window? Owner()
        => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } w } ? w : null;

    public Task<UnsavedChangesChoice> AskUnsavedChangesAsync(string documentName)
        => ShowAsync(
            Strings.UnsavedChanges,
            Strings.SaveChangesQuestion.With(documentName),
            UnsavedChangesChoice.Cancel,
            (Strings.Save, UnsavedChangesChoice.Save, true),
            (Strings.DontSave, UnsavedChangesChoice.Discard, false),
            (Strings.Cancel, UnsavedChangesChoice.Cancel, false));

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null)
        => ShowAsync(title, message, false, (confirmText, true, true), (cancelText ?? Strings.Cancel, false, false));

    /// <param name="dismissed">Result when the window is closed without pressing a button (Esc / close box).</param>
    private static async Task<T> ShowAsync<T>(string title, string message, T dismissed, params (string Text, T Value, bool IsDefault)[] buttons)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
        {
            return dismissed;
        }

        var dialog = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };

        foreach (var (text, value, isDefault) in buttons)
        {
            var button = new Button { Content = text, IsDefault = isDefault, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (isDefault)
            {
                button.Classes.Add("accent");
            }

            button.Click += (_, _) => dialog.Close(value);
            buttonRow.Children.Add(button);
        }

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                buttonRow,
            },
        };

        return await dialog.ShowDialog<object?>(owner) is T result ? result : dismissed;
    }
}
