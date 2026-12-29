using System.Globalization;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.Services;
using LingoCue.Core.Platform;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Text;

namespace LingoCue.App.ViewModels;

/// <summary>The command box's entries and the "next step" bar.</summary>
public partial class MainViewModel
{
    /// <summary>"Ara ya da komut" (Ctrl+K / ⌘K).</summary>
    public CommandBoxViewModel CommandBox { get; }

    /// <summary>Dialogs that belong to the window; it sets them when it opens.</summary>
    public Action? ShowShortcuts { get; set; }

    public Action? ShowAbout { get; set; }

    /// <summary>Closes the window without asking again; set by the window.</summary>
    public Action? CloseWindow { get; set; }

    [RelayCommand]
    private void OpenShortcuts() => ShowShortcuts?.Invoke();

    [RelayCommand]
    private void OpenAbout() => ShowAbout?.Invoke();

    public bool IsMac => _platform?.Platform == OsPlatform.MacOS;

    /// <summary>"Ctrl+Shift+S" as this computer writes it (⇧⌘S on a Mac).</summary>
    private string Keys(string shortcut) => FormatShortcut(shortcut, IsMac);

    internal static string FormatShortcut(string shortcut, bool mac)
        => !mac ? shortcut
            : (shortcut.Contains("Alt+", StringComparison.Ordinal) ? "⌥" : string.Empty)
              + (shortcut.Contains("Shift+", StringComparison.Ordinal) ? "⇧" : string.Empty)
              + (shortcut.Contains("Ctrl+", StringComparison.Ordinal) ? "⌘" : string.Empty)
              + (shortcut[(shortcut.LastIndexOf('+') + 1)..] is "Enter" ? "↩" : shortcut[(shortcut.LastIndexOf('+') + 1)..]);

    public string CommandBoxTip => Strings.CommandBoxTip.With(Keys("Ctrl+K"));

    public string CommandBoxShortcut => Keys("Ctrl+K");

    private IEnumerable<CommandBoxItem> CommandBoxEntries()
    {
        CommandBoxItem Do(string title, ICommand? command, string keywords, string? keys = null, object? parameter = null)
            => new(title, Strings.Command, () => command?.Execute(parameter), keywords, keys is null ? null : Keys(keys), () => command?.CanExecute(parameter) == true);

        // The workflow first: this is also what an empty box offers.
        yield return Do(Strings.TranscribeEllipsis, TranscribeCommand, Strings.KeywordsTranscribe, "Ctrl+T");
        yield return Do(Strings.CorrectEllipsis, CorrectCommand, Strings.KeywordsCorrect);
        yield return Do(Strings.TranslateEllipsis, TranslateCommand, Strings.KeywordsTranslate);
        yield return Do(Strings.ExportEllipsis, ExportCommand, Strings.KeywordsExport, "Ctrl+E");
        yield return Do(Strings.OpenVideoOrAudioEllipsis, OpenVideoCommand, Strings.KeywordsOpenVideo, "Ctrl+O");
        yield return Do(Strings.OpenProjectEllipsis, OpenProjectCommand, Strings.KeywordsOpenProject);

        foreach (var track in Tracks.Count > 1 ? Tracks.ToList() : [])
        {
            yield return new CommandBoxItem(track.Name, Strings.Track, () => SelectedTrack = track, Strings.KeywordsTrack.With(LanguageCodes.DisplayName(track.Language), track.Language),
                CanRun: () => track != SelectedTrack);
        }

        yield return Do(Strings.Save, SaveProjectCommand, Strings.KeywordsSave, "Ctrl+S");
        yield return Do(Strings.SaveAs, SaveProjectAsCommand, Strings.KeywordsSaveAs, "Ctrl+Shift+S");
        yield return Do(Strings.ImportSubtitlesEllipsis, ImportSubtitleCommand, Strings.KeywordsImport, "Ctrl+I");
        yield return Do(Strings.Undo, UndoCommand, "undo", "Ctrl+Z");
        yield return Do(Strings.Redo, RedoCommand, Strings.KeywordsRedo, "Ctrl+Y");

        if (Editor is { } editor)
        {
            CommandBoxItem Line(string title, ICommand command, string keywords, string? keys = null)
                => new(title, Strings.Command, () => { SelectedPanel = 0; command.Execute(null); }, keywords, keys is null ? null : Keys(keys), () => command.CanExecute(null));

            yield return Line(Strings.FindAndReplace, editor.OpenFindCommand, Strings.KeywordsFind, "Ctrl+F");
            yield return Line(Strings.NewLine, editor.AddCueCommand, Strings.KeywordsNewLine, "Ctrl+Enter");
            yield return Line(Strings.SplitLine, editor.SplitCueCommand, Strings.KeywordsSplit, "Ctrl+B");
            yield return Line(Strings.MergeWithNext, editor.MergeWithNextCommand, Strings.KeywordsMerge, "Ctrl+M");
        }

        if (Quality is { } quality)
        {
            yield return Do(Strings.FixOverlaps, quality.FixOverlapsCommand, Strings.KeywordsOverlaps);
            yield return Do(Strings.ExtendForReadingSpeed, quality.ExtendForReadingSpeedCommand, Strings.KeywordsReadingSpeed);
        }

        yield return Do(Strings.RetryFailedLines, RetryFailedLinesCommand, Strings.KeywordsRetry);
        yield return Do(Strings.TracksEllipsis, ManageTracksCommand, Strings.KeywordsTracks);
        yield return Do(Strings.GlossaryAndContextEllipsis, EditGlossaryCommand, Strings.KeywordsGlossary);
        yield return new CommandBoxItem(Strings.ChecksTab, Strings.Go, () => SelectedPanel = 2, Strings.KeywordsChecks, CanRun: () => HasProject);

        foreach (var (title, section, keywords) in s_styleSettings)
        {
            yield return new CommandBoxItem(title, Strings.Style, () => RevealStyle(section, title), Strings.KeywordsStyle + keywords, CanRun: () => HasProject);
        }

        yield return Do(Strings.PreferencesEllipsis, PreferencesCommand, Strings.KeywordsPreferences);
        yield return Do(Strings.ThemeSystem, SetThemeCommand, Strings.KeywordsTheme, parameter: AppTheme.System);
        yield return Do(Strings.ThemeLight, SetThemeCommand, Strings.KeywordsThemeLight, parameter: AppTheme.Light);
        yield return Do(Strings.ThemeDark, SetThemeCommand, Strings.KeywordsThemeDark, parameter: AppTheme.Dark);
        yield return Do(Strings.UserGuide, OpenUserGuideCommand, Strings.KeywordsGuide);
        if (ShowShortcuts is { } shortcuts)
        {
            yield return new CommandBoxItem(Strings.KeyboardShortcutsEllipsis, Strings.Command, shortcuts, Strings.KeywordsShortcuts);
        }

        yield return Do(Strings.CheckForUpdates, CheckForUpdatesCommand, Strings.KeywordsUpdates);
        yield return Do(Strings.CreateADiagnosticsPackageEllipsis, CreateDiagnosticsCommand, Strings.KeywordsDiagnostics);
        yield return Do(Strings.OpenTheLogFolder, OpenLogFolderCommand, Strings.KeywordsLogs);
        yield return Do(Strings.ReportABugGitHub, ReportIssueCommand, Strings.KeywordsBug);
        if (ShowAbout is { } about)
        {
            yield return new CommandBoxItem(Strings.AboutLingoCue, Strings.Command, about, Strings.KeywordsAbout);
        }

        foreach (var file in RecentFiles)
        {
            yield return new CommandBoxItem(file.FileName, Strings.RecentFile, () => file.Open.Execute(file.Path), Strings.KeywordsRecentFile + file.Kind, CanRun: () => file.Open.CanExecute(file.Path));
        }
    }

    // The titles are the labels in StyleEditorView: Reveal finds the row by its label.
    private static readonly (string Title, StyleSection Section, string Keywords)[] s_styleSettings =
    [
        (Strings.Templates, StyleSection.Templates, Strings.KeywordsTemplates),
        (Strings.Size, StyleSection.Text, Strings.KeywordsSize),
        (Strings.Font, StyleSection.Text, Strings.KeywordsFont),
        (Strings.LetterSpacing, StyleSection.Text, Strings.KeywordsLetterSpacing),
        (Strings.TextColor, StyleSection.Text, Strings.KeywordsTextColor),
        (Strings.OutlineWidth, StyleSection.Text, Strings.KeywordsOutlineWidth),
        (Strings.OutlineColor, StyleSection.Text, Strings.KeywordsOutlineColor),
        (Strings.Shadow, StyleSection.Text, "shadow"),
        (Strings.BackgroundBox, StyleSection.Box, Strings.KeywordsBox),
        (Strings.Opacity, StyleSection.Box, Strings.KeywordsOpacity),
        (Strings.CornerRadius, StyleSection.Box, Strings.KeywordsCornerRadius),
        (Strings.Alignment, StyleSection.Position, Strings.KeywordsAlignment),
        (Strings.TopBottomMargin, StyleSection.Position, Strings.KeywordsMargin),
        (Strings.SafeAreaGuides, StyleSection.Position, Strings.KeywordsSafeArea),
        (Strings.FadeInMs, StyleSection.Effects, Strings.KeywordsFade),
        (Strings.Karaoke, StyleSection.Effects, Strings.KeywordsKaraoke),
        (Strings.BilingualMode, StyleSection.Languages, Strings.KeywordsBilingual),
        (Strings.SubtitlesByLanguage, StyleSection.Languages, Strings.KeywordsPlan),
    ];

    private void RevealStyle(StyleSection section, string title)
    {
        SelectedPanel = 1;
        StyleEditor?.Reveal(section, title);
    }

    private IEnumerable<CommandBoxItem> CommandBoxLines(string query)
    {
        if (Editor is not { } editor)
        {
            yield break;
        }

        for (var i = 0; i < editor.Cues.Count; i++)
        {
            var row = editor.Cues[i];
            var text = SubtitleText.StripTags(row.Model.Text).ReplaceLineEndings(" ");
            if (QuickSearch.Contains(query, text))
            {
                yield return new CommandBoxItem(text, Strings.LineAtTime.With(CultureInfo.InvariantCulture, i + 1, row.Model.Start), () => GoToLine(row));
            }
        }
    }

    /// <summary>Shows the line in the list and moves the video there.</summary>
    private void GoToLine(CueViewModel row)
    {
        if (Editor is not { } editor)
        {
            return;
        }

        SelectedPanel = 0;
        if (!editor.VisibleCues.Contains(row))
        {
            editor.ShowChangedOnly = false;
            editor.LanguageFilter = null;
        }

        editor.SelectedCue = row;
    }

    // ---------------------------------------------------------------- next step

    /// <summary>What a finished job suggests; null hides the bar.</summary>
    [ObservableProperty]
    public partial NextStep? NextStep { get; private set; }

    [RelayCommand]
    private void DismissNextStep() => NextStep = null;

    /// <summary>A button of the bar: the bar has done its job, then the command runs.</summary>
    [RelayCommand]
    private void TakeNextStep(NextStepAction action)
    {
        NextStep = null;
        if (action.Go.CanExecute(null))
        {
            action.Go.Execute(null);
        }
    }

    private void SuggestAfterTranscription(SubtitleTrack track, int doubtful)
    {
        var rules = Editor?.RulesFor(track.Language) ?? ReadingRules.Default;
        var problems = QualityCheck.Check(track, rules).Select(i => i.CueId).Distinct().Count();
        NextStep = NextStep.AfterTranscription(track.Cues.Count, doubtful, problems, new RelayCommand(() => SelectedPanel = 2), CorrectCommand, TranslateCommand);
    }

    private void ShowLinesToReview()
    {
        SelectedPanel = 0;
        if (Editor is { } editor)
        {
            editor.ShowChangedOnly = true;
        }
    }

    private void SuggestAfterExport(string path) => NextStep = NextStep.AfterExport(Path.GetFileName(path), new RelayCommand(() => _fileManager?.Reveal(path)));
}
