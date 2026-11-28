using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.Playback;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Text;
using PropertyChangedEventArgs = System.ComponentModel.PropertyChangedEventArgs;

namespace LingoCue.App.ViewModels;

/// <summary>
/// The cue list of the active track plus the edit panel. Keeps the list sorted by start time,
/// follows the playhead and seeks the player when the user picks a row.
/// </summary>
public sealed partial class SubtitleEditorViewModel : ViewModelBase
{
    private static readonly TimeSpan s_defaultCueLength = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_minGap = CueEditing.MinGap;
    private readonly IVideoPlayer _player;
    private ReadingRules _rules = ReadingRules.Default;
    private SubtitleTrack? _track;
    private bool _selectingFromPlayback;
    private CueViewModel? _current;

    public SubtitleEditorViewModel(IVideoPlayer player)
    {
        _player = player;
        _player.PropertyChanged += OnPlayerPropertyChanged;
    }

    /// <summary>
    /// Raised after any edit (text, time, add, delete). The argument is the undo coalescing key: edits with
    /// the same key in quick succession form one undo step; null always starts a new step.
    /// </summary>
    public event EventHandler<string?>? Edited;

    public ObservableCollection<CueViewModel> Cues { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCueCommand))]
    [NotifyCanExecuteChangedFor(nameof(SetStartToPlayheadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SetEndToPlayheadCommand))]
    [NotifyCanExecuteChangedFor(nameof(RevertToOriginalCommand))]
    [NotifyCanExecuteChangedFor(nameof(MarkReviewedCommand))]
    [NotifyCanExecuteChangedFor(nameof(SetLanguageCommand))]
    [NotifyCanExecuteChangedFor(nameof(CycleLanguageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NudgeBackCommand), nameof(NudgeForwardCommand), nameof(NudgeStartBackCommand), nameof(NudgeStartForwardCommand))]
    [NotifyCanExecuteChangedFor(nameof(SplitCueCommand), nameof(MergeWithNextCommand))]
    public partial CueViewModel? SelectedCue { get; set; }

    /// <summary>While playing, select the cue under the playhead.</summary>
    [ObservableProperty]
    public partial bool FollowPlayback { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCueCommand))]
    public partial bool HasTrack { get; private set; }

    public bool HasSelection => SelectedCue is not null;

    public string Summary => Cues.Count == 0
        ? "Altyazı yok"
        : $"{Cues.Count} satır · {Cues.Count(c => c.HasError)} hata · {Cues.Count(c => c.HasWarning)} uyarı" +
          (!HasSourceTrack ? string.Empty : IsTranslation ? $" · {ReviewCount} kontrol bekliyor" : $" · {ChangedCount} değişti · {ReviewCount} kontrol bekliyor");

    /// <summary>Reading rules for a track language (English allows a higher reading speed than Turkish).</summary>
    public Func<string?, ReadingRules> RulesFor { get; set; } = _ => ReadingRules.Default;

    /// <summary>Re-evaluates the rows, e.g. after the reading rules changed in the settings.</summary>
    public void Refresh() => Load(_track, _sourceTrack);

    /// <summary>Selects the row of the cue with this id (e.g. after undo rebuilt the list).</summary>
    public void SelectCue(int id)
    {
        if (Cues.FirstOrDefault(c => c.Model.Id == id) is { } row)
        {
            _selectingFromPlayback = true; // keep the video where it is
            try
            {
                SelectedCue = row;
            }
            finally
            {
                _selectingFromPlayback = false;
            }
        }
    }

    /// <summary>The track this one was derived from (correction/translation); its cue texts are shown as originals.</summary>
    private SubtitleTrack? _sourceTrack;

    /// <summary>Show only lines changed by a pass or flagged for review.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibleCues))]
    [NotifyCanExecuteChangedFor(nameof(AddCueCommand))]
    public partial bool ShowChangedOnly { get; set; }

    [ObservableProperty]
    public partial bool HasSourceTrack { get; private set; }

    /// <summary>The loaded track is a translation (its lines differ from the source by nature).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterLabel), nameof(FilterTip))]
    public partial bool IsTranslation { get; private set; }

    public string FilterLabel => IsTranslation ? "Kontrol bekleyenler" : "Değişenler";

    public string FilterTip => IsTranslation
        ? "Yalnızca kontrol bekleyen ya da çevrilemeyen satırları göster"
        : "Yalnızca yapay zekânın değiştirdiği ya da kontrol bekleyen satırları göster";

    /// <summary>The grid's rows: the live list, or a snapshot of the interesting lines while filtering.</summary>
    public IEnumerable<CueViewModel> VisibleCues => ShowChangedOnly || LanguageFilter is not null
        ? [.. Cues.Where(c => (!ShowChangedOnly || c.IsOfInterest) && (LanguageFilter is null || LanguageOf(c) == LanguageFilter))]
        : Cues;

    /// <summary>The track's lines are in more than one language: rows show a language badge and can be filtered by it.</summary>
    [ObservableProperty]
    public partial bool IsMixedLanguage { get; private set; }

    /// <summary>Show only lines in this language (primary subtag); null = all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibleCues))]
    [NotifyCanExecuteChangedFor(nameof(AddCueCommand))]
    public partial string? LanguageFilter { get; set; }

    /// <summary>Languages a line can be set to: the track's own, then Turkish, English and Korean.</summary>
    public IReadOnlyList<string> LanguageChoices => [.. (_track?.SpokenLanguages() ?? []).Concat(["tr", "en", "ko"]).Select(LanguageCodes.Primary).Distinct(StringComparer.Ordinal)];

    /// <summary>Sets the selected line's language (from the row menu or the language buttons).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetLanguage(string? language)
    {
        if (SelectedCue is { } vm && !string.IsNullOrWhiteSpace(language))
        {
            WithEditKey(null, () => vm.Language = language);
        }
    }

    /// <summary>Moves the selected line to the next language of the track (Ctrl+Shift+L).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CycleLanguage()
    {
        if (_track is null || SelectedCue is not { } vm)
        {
            return;
        }

        var choices = LanguageChoices;
        var index = choices.ToList().IndexOf(LanguageOf(vm));
        SetLanguage(choices[(index + 1) % choices.Count]);
    }

    private string LanguageOf(CueViewModel vm) => _track is null ? string.Empty : LanguageCodes.Primary(_track.LanguageOf(vm.Model));

    private CueViewModel NewRow(Cue cue)
        => new(cue, RulesFor(_track?.LanguageOf(cue) ?? cue.Language)) { ShowLanguage = IsMixedLanguage, TrackLanguage = _track?.Language };

    private void OnCueLanguageChanged(object? sender, EventArgs e)
    {
        if (sender is not CueViewModel vm || _track is null)
        {
            return;
        }

        // A line that is now in the track's own language needs no language of its own.
        vm.SetRules(RulesFor(_track.LanguageOf(vm.Model)));
        var mixed = _track.IsMixedLanguage();
        if (mixed != IsMixedLanguage)
        {
            IsMixedLanguage = mixed;
            foreach (var row in Cues)
            {
                row.ShowLanguage = mixed;
            }
        }

        OnPropertyChanged(nameof(LanguageFilterOptions));
        OnPropertyChanged(nameof(LanguageChoices));
    }

    /// <summary>The language filter's entries: all languages, then each language of the track.</summary>
    public IReadOnlyList<LanguageOption> LanguageFilterOptions =>
        [new(null, "Tüm diller"), .. (_track?.SpokenLanguages() ?? []).Select(l => new LanguageOption(LanguageCodes.Primary(l), $"{LanguageCodes.Badge(l)} · {LanguageCodes.DisplayName(l)}"))];

    public LanguageOption? SelectedLanguageFilter
    {
        get => LanguageFilterOptions.FirstOrDefault(o => o.Code == LanguageFilter);
        set
        {
            LanguageFilter = value?.Code;
            OnPropertyChanged();
        }
    }

    public int ChangedCount => Cues.Count(c => c.IsChanged);

    public int ReviewCount => Cues.Count(c => c.NeedsReview || c.LlmFailed);

    private bool CanAddCue => HasTrack && !ShowChangedOnly && LanguageFilter is null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RevertToOriginal()
    {
        if (SelectedCue is { OriginalText: { } original } vm)
        {
            vm.Text = original;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MarkReviewed() => SelectedCue?.ClearMarks();

    public void Load(SubtitleTrack? track, SubtitleTrack? sourceTrack = null)
    {
        _rules = RulesFor(track?.Language);
        IsMixedLanguage = track?.IsMixedLanguage() == true;
        LanguageFilter = null;
        _sourceTrack = track is { SourceTrackId: { } sourceId } && sourceTrack?.Id == sourceId ? sourceTrack : null;
        HasSourceTrack = _sourceTrack is not null;
        IsTranslation = track?.Kind == TrackKind.Translation;
        if (!HasSourceTrack)
        {
            ShowChangedOnly = false;
        }

        var originals = _sourceTrack?.Cues.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Text);
        foreach (var vm in Cues)
        {
            Detach(vm);
        }

        Cues.Clear();
        SelectedCue = null;
        _current = null;
        _track = track;
        HasTrack = track is not null;
        OnPropertyChanged(nameof(LanguageFilterOptions));
        OnPropertyChanged(nameof(SelectedLanguageFilter));
        OnPropertyChanged(nameof(LanguageChoices));
        if (track is null)
        {
            OnPropertyChanged(nameof(Summary));
            RowsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        track.Sort();
        foreach (var cue in track.Cues)
        {
            var original = originals is not null && cue.SourceCueId is { } sourceCueId && originals.TryGetValue(sourceCueId, out var text) ? text : null;
            Cues.Add(Attach(new CueViewModel(cue, RulesFor(track.LanguageOf(cue)))
            {
                OriginalText = original, CompareToOriginal = !IsTranslation, ShowLanguage = IsMixedLanguage, TrackLanguage = track.Language,
            }));
        }

        Renumber();
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(VisibleCues));
        OnPropertyChanged(nameof(HasSpeakers));
        UpdateCurrent(_player.Position);
        RowsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(CanAddCue))]
    private void AddCue()
    {
        if (_track is null)
        {
            return;
        }

        // Start at the playhead (or right after the selected cue without a video); if a cue is
        // already showing there, start right after it so the new cue never overlaps.
        var start = _player.IsLoaded ? _player.Position : (SelectedCue?.End + s_minGap ?? TimeSpan.Zero);
        if (_track.CueAt(start) is { } covering)
        {
            start = covering.End + s_minGap;
        }

        var next = _track.Cues.Where(c => c.Start > start).MinBy(c => c.Start);
        var end = start + s_defaultCueLength;
        if (next is not null && end > next.Start - s_minGap)
        {
            end = next.Start - s_minGap;
        }

        if (end <= start)
        {
            end = start + TimeSpan.FromMilliseconds(500);
        }

        var cue = new Cue(_track.NextCueId(), start, end, string.Empty);
        var index = InsertIndex(start);
        _track.Cues.Insert(index, cue);
        var vm = Attach(NewRow(cue));
        Cues.Insert(index, vm);
        Renumber();
        SelectedCue = vm;
        RaiseEdited();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteCue()
    {
        if (_track is null || SelectedCue is not { } vm)
        {
            return;
        }

        var index = Cues.IndexOf(vm);
        Detach(vm);
        _track.Cues.Remove(vm.Model);
        Cues.Remove(vm);
        Renumber();
        SelectedCue = Cues.Count == 0 ? null : Cues[Math.Min(index, Cues.Count - 1)];
        RaiseEdited();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetStartToPlayhead() => SelectedCue?.SetStart(_player.Position);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SetEndToPlayhead() => SelectedCue?.SetEnd(_player.Position);

    /// <summary>Plays from a little before a doubtful word so it can be heard in context.</summary>
    [RelayCommand]
    private void PlayWord(Word word)
    {
        if (_player.IsLoaded)
        {
            var from = word.Start - TimeSpan.FromMilliseconds(600);
            _player.Seek(from < TimeSpan.Zero ? TimeSpan.Zero : from);
            _player.Play();
        }
    }

    partial void OnSelectedCueChanged(CueViewModel? value)
    {
        // A row picked by the user jumps the video there; one picked by playback must not seek.
        if (value is not null && !_selectingFromPlayback && _player.IsLoaded)
        {
            _player.Seek(value.Start);
        }
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IVideoPlayer.Position))
        {
            UpdateCurrent(_player.Position);
        }
    }

    private void UpdateCurrent(TimeSpan position)
    {
        var current = _track?.CueAt(position) is { } cue ? Cues.FirstOrDefault(c => c.Model == cue) : null;
        if (current == _current)
        {
            return;
        }

        if (_current is not null)
        {
            _current.IsCurrent = false;
        }

        _current = current;
        if (current is null)
        {
            return;
        }

        current.IsCurrent = true;
        if (FollowPlayback && _player.IsPlaying && SelectedCue != current)
        {
            _selectingFromPlayback = true;
            try
            {
                SelectedCue = current;
            }
            finally
            {
                _selectingFromPlayback = false;
            }
        }
    }

    private CueViewModel Attach(CueViewModel vm)
    {
        vm.Changed += OnCueChanged;
        vm.StartChanged += OnCueStartChanged;
        vm.LanguageChanged += OnCueLanguageChanged;
        return vm;
    }

    private void Detach(CueViewModel vm)
    {
        vm.Changed -= OnCueChanged;
        vm.StartChanged -= OnCueStartChanged;
        vm.LanguageChanged -= OnCueLanguageChanged;
    }

    private void OnCueChanged(object? sender, EventArgs e) => RaiseEdited(_hasKeyOverride ? _keyOverride : "edit");

    // Row edits raised while this is set use its key instead of "edit" (one undo step per operation).
    private bool _hasKeyOverride;
    private string? _keyOverride;

    private void WithEditKey(string? key, Action action)
    {
        _hasKeyOverride = true;
        _keyOverride = key;
        try
        {
            action();
        }
        finally
        {
            _hasKeyOverride = false;
            _keyOverride = null;
        }
    }

    /// <summary>A key no earlier edit used: the operation becomes its own undo step, even when it changes many rows.</summary>
    private static string UniqueKey(string name) => $"{name}:{Guid.NewGuid():N}";

    // Keep list and model ordered by start time after a start edit.
    private void OnCueStartChanged(object? sender, EventArgs e)
    {
        if (_track is null || sender is not CueViewModel vm)
        {
            return;
        }

        var oldIndex = Cues.IndexOf(vm);
        _track.Cues.Remove(vm.Model);
        var newIndex = InsertIndex(vm.Start);
        _track.Cues.Insert(newIndex, vm.Model);
        if (newIndex != oldIndex)
        {
            Cues.Move(oldIndex, newIndex);
            RowsChanged?.Invoke(this, EventArgs.Empty);
            Renumber();
        }
    }

    private int InsertIndex(TimeSpan start)
    {
        var cues = _track!.Cues;
        var index = 0;
        while (index < cues.Count && cues[index].Start <= start)
        {
            index++;
        }

        return index;
    }

    private void Renumber()
    {
        for (var i = 0; i < Cues.Count; i++)
        {
            Cues[i].Number = i + 1;
        }
    }

    // ---------------------------------------------------------------- find / replace

    private int _matchIndex = -1;

    [ObservableProperty]
    public partial bool IsFindOpen { get; set; }

    [ObservableProperty]
    public partial string FindText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReplaceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool MatchCase { get; set; }

    [ObservableProperty]
    public partial bool WholeWord { get; set; }

    [ObservableProperty]
    public partial string? FindStatus { get; private set; }

    /// <summary>Raised when the find bar opens, so the view can focus the search box.</summary>
    public event EventHandler? FindOpened;

    [RelayCommand]
    private void OpenFind()
    {
        IsFindOpen = true;
        FindOpened?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CloseFind()
    {
        IsFindOpen = false;
        FindStatus = null;
    }

    partial void OnFindTextChanged(string value) => ResetFind();

    partial void OnMatchCaseChanged(bool value) => ResetFind();

    partial void OnWholeWordChanged(bool value) => ResetFind();

    private void ResetFind()
    {
        _matchIndex = -1;
        var count = Matches().Count;
        FindStatus = FindText.Length == 0 ? null : count == 0 ? "Bulunamadı" : $"{count} eşleşme";
    }

    private List<Core.Text.TextMatch> Matches()
        => _track is null || FindText.Length == 0
            ? []
            : [.. Core.Text.TextSearch.FindAll(Cues.Select(c => c.Model), FindText, MatchCase, WholeWord)];

    [RelayCommand]
    private void FindNext() => Step(+1);

    [RelayCommand]
    private void FindPrevious() => Step(-1);

    private void Step(int direction)
    {
        var matches = Matches();
        if (matches.Count == 0)
        {
            FindStatus = FindText.Length == 0 ? null : "Bulunamadı";
            return;
        }

        if (_matchIndex < 0)
        {
            // Start from the selected line, so "next" means after what the user is looking at.
            var selected = SelectedCue is null ? -1 : Cues.IndexOf(SelectedCue);
            var first = matches.FindIndex(m => Cues.IndexOf(Cues.First(c => c.Model == m.Cue)) >= selected);
            _matchIndex = direction > 0 ? Math.Max(0, first) : (first <= 0 ? matches.Count - 1 : first - 1);
        }
        else
        {
            _matchIndex = (_matchIndex + direction + matches.Count) % matches.Count;
        }

        Show(matches, _matchIndex);
    }

    private void Show(List<Core.Text.TextMatch> matches, int index)
    {
        SelectedCue = Cues.FirstOrDefault(c => c.Model == matches[index].Cue);
        FindStatus = $"{index + 1} / {matches.Count}";
    }

    [RelayCommand]
    private void ReplaceOne()
    {
        var matches = Matches();
        if (matches.Count == 0)
        {
            FindStatus = "Bulunamadı";
            return;
        }

        var index = _matchIndex < 0 ? 0 : Math.Min(_matchIndex, matches.Count - 1);
        var match = matches[index];
        var row = Cues.First(c => c.Model == match.Cue);
        var text = match.Cue.Text;
        row.Text = string.Concat(text.AsSpan(0, match.Index), ReplaceText, text.AsSpan(match.Index + match.Length));

        var remaining = Matches();
        _matchIndex = remaining.Count == 0 ? -1 : Math.Min(index, remaining.Count - 1);
        if (_matchIndex >= 0)
        {
            Show(remaining, _matchIndex);
        }
        else
        {
            FindStatus = "Hepsi değiştirildi";
        }
    }

    [RelayCommand]
    private void ReplaceAll()
    {
        var matches = Matches();
        if (matches.Count == 0)
        {
            FindStatus = "Bulunamadı";
            return;
        }

        // Through the row view models so the grid updates; back to front keeps indexes valid.
        WithEditKey(UniqueKey("replace"), () =>
        {
            foreach (var group in matches.GroupBy(m => m.Cue))
            {
                var text = group.Key.Text;
                foreach (var match in group.OrderByDescending(m => m.Index))
                {
                    text = string.Concat(text.AsSpan(0, match.Index), ReplaceText, text.AsSpan(match.Index + match.Length));
                }

                Cues.First(c => c.Model == group.Key).Text = text;
            }
        });

        _matchIndex = -1;
        FindStatus = $"{matches.Count} yerde değiştirildi";
    }

    // ---------------------------------------------------------------- timing and structure edits

    private static readonly TimeSpan s_nudgeStep = TimeSpan.FromMilliseconds(100);

    /// <summary>The active track (the timeline draws it and clamps drags against it).</summary>
    public SubtitleTrack? Track => _track;

    /// <summary>Reading rules of the active track's language.</summary>
    public ReadingRules Rules => _rules;

    /// <summary>Raised when the rows were rebuilt or reordered (split, merge, quick fixes, track change).</summary>
    public event EventHandler? RowsChanged;

    /// <summary>Set by the view: the caret position in the text box while it has focus, otherwise null.</summary>
    public Func<int?>? TextCaret { get; set; }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void NudgeBack() => Nudge(-s_nudgeStep, startOnly: false);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void NudgeForward() => Nudge(s_nudgeStep, startOnly: false);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void NudgeStartBack() => Nudge(-s_nudgeStep, startOnly: true);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void NudgeStartForward() => Nudge(s_nudgeStep, startOnly: true);

    private void Nudge(TimeSpan delta, bool startOnly)
    {
        if (_track is null || SelectedCue is not { } vm)
        {
            return;
        }

        if (CueEditing.Nudge(_track, vm.Model, delta, startOnly) != TimeSpan.Zero)
        {
            // Repeated presses on the same line form one undo step.
            WithEditKey($"nudge:{vm.Model.Id}:{startOnly}", () => vm.NotifyTimesChanged(startMoved: true));
        }
    }

    /// <summary>Applies times from a timeline drag as one undo step.</summary>
    public void ApplyTimes(CueViewModel row, TimeSpan start, TimeSpan end)
    {
        ArgumentNullException.ThrowIfNull(row);
        WithEditKey(UniqueKey("drag"), () => row.SetTimes(start, end));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SplitCue()
    {
        if (_track is null || SelectedCue is not { } vm)
        {
            return;
        }

        var second = CueEditing.Split(_track, vm.Model, _player.Position, TextCaret?.Invoke());
        if (second is null)
        {
            return;
        }

        var firstId = vm.Model.Id;
        Rebuild(firstId);
        RaiseEdited();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MergeWithNext()
    {
        if (_track is null || SelectedCue is not { } vm)
        {
            return;
        }

        if (CueEditing.MergeWithNext(_track, vm.Model, _rules.MaxCharsPerLine))
        {
            Rebuild(vm.Model.Id);
            RaiseEdited();
        }
    }

    /// <summary>Rebuilds the rows after the track was changed directly (split, merge, quick fixes) and reselects a line.</summary>
    public void Rebuild(int? selectId = null)
    {
        Load(_track, _sourceTrack);
        if (selectId is { } id)
        {
            SelectCue(id);
        }
    }

    /// <summary>Records a change made directly on <see cref="Track"/> (e.g. a quick fix) as one undo step.</summary>
    public void NotifyTrackEdited() => RaiseEdited();

    private void RaiseEdited(string? coalesceKey = null)
    {
        OnPropertyChanged(nameof(Summary));
        Edited?.Invoke(this, coalesceKey);
    }
}
