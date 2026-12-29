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

    public string CommandBoxTip => $"Komut, ayar, iz ya da satır ara ({Keys("Ctrl+K")})";

    public string CommandBoxShortcut => Keys("Ctrl+K");

    private IEnumerable<CommandBoxItem> CommandBoxEntries()
    {
        CommandBoxItem Do(string title, ICommand? command, string keywords, string? keys = null, object? parameter = null)
            => new(title, "Komut", () => command?.Execute(parameter), keywords, keys is null ? null : Keys(keys), () => command?.CanExecute(parameter) == true);

        // The workflow first: this is also what an empty box offers.
        yield return Do("Transkribe et…", TranscribeCommand, "yazıya dök konuşma tanı altyazı oluştur whisper", "Ctrl+T");
        yield return Do("Düzelt…", CorrectCommand, "yapay zeka yazım hataları ai");
        yield return Do("Çevir…", TranslateCommand, "çeviri tercüme dil ingilizce türkçe korece translate");
        yield return Do("Dışa aktar…", ExportCommand, "srt vtt ass mp4 video göm export kaydet", "Ctrl+E");
        yield return Do("Video veya ses aç…", OpenVideoCommand, "dosya mp4 mov wav mp3 open", "Ctrl+O");
        yield return Do("Proje aç…", OpenProjectCommand, "dosya lingocue open");

        foreach (var track in Tracks.Count > 1 ? Tracks.ToList() : [])
        {
            yield return new CommandBoxItem(track.Name, "İz", () => SelectedTrack = track, $"iz altyazı {LanguageCodes.DisplayName(track.Language)} {track.Language}",
                CanRun: () => track != SelectedTrack);
        }

        yield return Do("Kaydet", SaveProjectCommand, "proje save", "Ctrl+S");
        yield return Do("Farklı kaydet…", SaveProjectAsCommand, "proje save as", "Ctrl+Shift+S");
        yield return Do("Altyazı içe aktar…", ImportSubtitleCommand, "srt vtt ass import", "Ctrl+I");
        yield return Do("Geri al", UndoCommand, "undo", "Ctrl+Z");
        yield return Do("Yinele", RedoCommand, "ileri al redo", "Ctrl+Y");

        if (Editor is { } editor)
        {
            CommandBoxItem Line(string title, ICommand command, string keywords, string? keys = null)
                => new(title, "Komut", () => { SelectedPanel = 0; command.Execute(null); }, keywords, keys is null ? null : Keys(keys), () => command.CanExecute(null));

            yield return Line("Bul ve değiştir…", editor.OpenFindCommand, "ara metin find replace", "Ctrl+F");
            yield return Line("Yeni satır", editor.AddCueCommand, "ekle altyazı", "Ctrl+Enter");
            yield return Line("Satırı böl", editor.SplitCueCommand, "ayır split", "Ctrl+B");
            yield return Line("Sonrakiyle birleştir", editor.MergeWithNextCommand, "satır merge", "Ctrl+M");
        }

        if (Quality is { } quality)
        {
            yield return Do("Çakışmaları gider", quality.FixOverlapsCommand, "kontrol üst üste binen satırlar");
            yield return Do("Okuma hızı için uzat", quality.ExtendForReadingSpeedCommand, "kontrol hızlı okunan satırlar süre");
        }

        yield return Do("Başarısız satırları yeniden dene", RetryFailedLinesCommand, "çeviri düzeltme hata");
        yield return Do("İzler…", ManageTracksCommand, "iz yönet sil çoğalt ad");
        yield return Do("Sözlük ve bağlam…", EditGlossaryCommand, "terim glossary");
        yield return new CommandBoxItem("Kontrol sekmesi", "Git", () => SelectedPanel = 2, "hata uyarı kalite okuma hızı", CanRun: () => HasProject);

        foreach (var (title, section, keywords) in s_styleSettings)
        {
            yield return new CommandBoxItem(title, "Stil", () => RevealStyle(section, title), "stil görünüm " + keywords, CanRun: () => HasProject);
        }

        yield return Do("Tercihler…", PreferencesCommand, "ayarlar api anahtarı gemini ollama model settings");
        yield return Do("Tema: Sistem", SetThemeCommand, "görünüm", parameter: AppTheme.System);
        yield return Do("Tema: Açık", SetThemeCommand, "görünüm aydınlık light", parameter: AppTheme.Light);
        yield return Do("Tema: Koyu", SetThemeCommand, "görünüm karanlık gece dark", parameter: AppTheme.Dark);
        yield return Do("Kullanım kılavuzu", OpenUserGuideCommand, "yardım help");
        if (ShowShortcuts is { } shortcuts)
        {
            yield return new CommandBoxItem("Klavye kısayolları…", "Komut", shortcuts, "yardım tuş");
        }

        yield return Do("Güncellemeleri denetle", CheckForUpdatesCommand, "sürüm yeni update");
        yield return Do("Tanılama paketi oluştur…", CreateDiagnosticsCommand, "yardım hata log");
        yield return Do("Log klasörünü aç", OpenLogFolderCommand, "yardım hata");
        yield return Do("Hata bildir (GitHub)", ReportIssueCommand, "yardım sorun issue");
        if (ShowAbout is { } about)
        {
            yield return new CommandBoxItem("LingoCue hakkında", "Komut", about, "sürüm lisans version");
        }

        foreach (var file in RecentFiles)
        {
            yield return new CommandBoxItem(file.FileName, "Son dosya", () => file.Open.Execute(file.Path), "aç " + file.Kind, CanRun: () => file.Open.CanExecute(file.Path));
        }
    }

    // The titles are the labels in StyleEditorView: Reveal finds the row by its label.
    private static readonly (string Title, StyleSection Section, string Keywords)[] s_styleSettings =
    [
        ("Şablonlar", StyleSection.Templates, "hazır youtube netflix shorts"),
        ("Boyut", StyleSection.Text, "yazı büyüklüğü punto font size"),
        ("Font", StyleSection.Text, "yazı tipi"),
        ("Harf aralığı", StyleSection.Text, "yazı"),
        ("Yazı rengi", StyleSection.Text, "renk color"),
        ("Kontur kalınlığı", StyleSection.Text, "kenarlık dış çizgi outline"),
        ("Kontur rengi", StyleSection.Text, "kenarlık renk outline"),
        ("Gölge", StyleSection.Text, "shadow"),
        ("Arka plan kutusu", StyleSection.Box, "zemin şerit bant background"),
        ("Opaklık (%)", StyleSection.Box, "kutu saydamlık"),
        ("Köşe yuvarlaklığı", StyleSection.Box, "kutu"),
        ("Hizalama", StyleSection.Position, "konum üst alt orta sol sağ"),
        ("Alt/üst boşluk", StyleSection.Position, "konum kenar yükseklik"),
        ("Güvenli alan kılavuzları", StyleSection.Position, "konum"),
        ("Belirme (ms)", StyleSection.Effects, "efekt fade solma"),
        ("Karaoke", StyleSection.Effects, "kelime kelime vurgulama shorts"),
        ("İki dilli mod", StyleSection.Languages, "ikinci iz çift dil"),
        ("Dile göre altyazı", StyleSection.Languages, "plan karışık dil"),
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
                yield return new CommandBoxItem(text, string.Create(CultureInfo.InvariantCulture, $"Satır {i + 1} · {row.Model.Start:m\\:ss}"), () => GoToLine(row));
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
