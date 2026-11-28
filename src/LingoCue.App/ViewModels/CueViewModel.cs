using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using LingoCue.Core.Formats;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Text;
using LingoCue.Core.Time;

namespace LingoCue.App.ViewModels;

/// <summary>Row/editor view of one <see cref="Cue"/>. Writes go straight to the model and raise <see cref="Changed"/>.</summary>
public sealed partial class CueViewModel(Cue cue, ReadingRules rules) : ObservableObject
{
    private static readonly CultureInfo s_tr = CultureInfo.GetCultureInfo("tr-TR");

    public event EventHandler? Changed;

    /// <summary>Raised when the start time changed, so the list can re-sort.</summary>
    public event EventHandler? StartChanged;

    private ReadingRules _rules = rules;

    /// <summary>Raised when the line's language changed, so the editor can give it that language's rules.</summary>
    public event EventHandler? LanguageChanged;

    public Cue Model => cue;

    /// <summary>1-based row number in the current order (not the stable id).</summary>
    [ObservableProperty]
    public partial int Number { get; set; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public TimeSpan Start => cue.Start;

    public TimeSpan End => cue.End;

    public string StartText => Timecode.Format(cue.Start);

    public string EndText => Timecode.Format(cue.End);

    public string DurationText => cue.Duration.TotalSeconds.ToString("0.00", s_tr);

    /// <summary>Editable start time (<c>hh:mm:ss.fff</c>). Invalid input or a start after the end is rejected.</summary>
    public string StartInput
    {
        get => StartText;
        set
        {
            if (SubtitleTime.TryParseSrtOrVtt(value, out var start) && start < cue.End && start != cue.Start)
            {
                cue.Start = start;
                OnTimesChanged();
                StartChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                OnPropertyChanged(); // revert the text box
            }
        }
    }

    /// <summary>Editable end time. Must be after the start.</summary>
    public string EndInput
    {
        get => EndText;
        set
        {
            if (SubtitleTime.TryParseSrtOrVtt(value, out var end) && end > cue.Start && end != cue.End)
            {
                cue.End = end;
                OnTimesChanged();
            }
            else
            {
                OnPropertyChanged();
            }
        }
    }

    public string Text
    {
        get => cue.Text;
        set
        {
            var normalized = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            if (normalized == cue.Text)
            {
                return;
            }

            cue.Text = normalized;

            // Editing a flagged line means a person has looked at it.
            cue.Marks &= ~(CueMarks.NeedsReview | CueMarks.LlmFailed);
            OnPropertyChanged();
            OnPropertyChanged(nameof(OneLineText));
            OnMarksChanged();
            OnReadingChanged();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Text of the linked cue in the source track (set for corrected/translated tracks).</summary>
    public string? OriginalText { get; init; }

    public bool HasOriginal => OriginalText is not null;

    /// <summary>False for translations: every line differs from its source there, so "changed" says nothing.</summary>
    public bool CompareToOriginal { get; init; } = true;

    public bool IsChanged => CompareToOriginal && OriginalText is not null && !string.Equals(OriginalText, cue.Text, StringComparison.Ordinal);

    public bool NeedsReview => cue.Marks.HasFlag(CueMarks.NeedsReview);

    public bool LlmFailed => cue.Marks.HasFlag(CueMarks.LlmFailed);

    /// <summary>Needs a person: flagged for review or failed in the LLM pass.</summary>
    public bool IsFlagged => NeedsReview || LlmFailed;

    /// <summary>Shown by the "changed only" filter: edited by the pass or flagged for a person.</summary>
    public bool IsOfInterest => IsChanged || NeedsReview || LlmFailed;

    /// <summary>One glyph for the mark column: ✕ failed, ! review, ● changed.</summary>
    public string MarkGlyph => LlmFailed ? "✕" : NeedsReview ? "!" : IsChanged ? "●" : string.Empty;

    public string? MarkTip => LlmFailed ? "Yapay zekâ bu satırı işleyemedi; orijinal metin bırakıldı."
        : NeedsReview ? (cue.SourceCueId is null
            ? "Ses tanıma bu satırdan emin değil (ya da sessizlikten uydurmuş olabilir); dinleyip kontrol edin."
            : "Çok değişti, kontrol edin.")
        : IsChanged ? "Yapay zekâ ya da siz değiştirdiniz."
        : null;

    /// <summary>Tooltip for the text cell: problems plus the original text when it differs.</summary>
    public string? TextTip
    {
        get
        {
            var parts = new List<string>();
            if (IssuesText.Length > 0)
            {
                parts.Add(IssuesText);
            }

            if (IsChanged)
            {
                parts.Add("Orijinal: " + SubtitleText.StripTags(OriginalText!).Replace("\n", " ⏎ ", StringComparison.Ordinal));
            }

            return parts.Count == 0 ? null : string.Join("\n", parts);
        }
    }

    /// <summary>Clears the review/failed marks (the user has looked at the line).</summary>
    public void ClearMarks()
    {
        if ((cue.Marks & (CueMarks.NeedsReview | CueMarks.LlmFailed)) == 0)
        {
            return;
        }

        cue.Marks &= ~(CueMarks.NeedsReview | CueMarks.LlmFailed);
        OnMarksChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Words speech recognition was unsure of, while the line still waits for review (only on the
    /// recognized track itself: derived tracks have their own text).
    /// </summary>
    public IReadOnlyList<Word> DoubtfulWords => cue.SourceCueId is null && NeedsReview
        ? [.. cue.Words.Where(w => w.Confidence < Core.Segmentation.AsrReview.DoubtfulConfidence)]
        : [];

    public bool HasDoubtfulWords => DoubtfulWords.Count > 0;

    /// <summary>Text for the grid cell: formatting tags hidden, line breaks shown as a separator.</summary>
    public string OneLineText => SubtitleText.StripTags(cue.Text).Replace("\n", " ⏎ ", StringComparison.Ordinal);

    public string? Speaker
    {
        get => cue.Speaker;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (normalized == cue.Speaker)
            {
                return;
            }

            cue.Speaker = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSpeaker));
            OnPropertyChanged(nameof(SpeakerBadge));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool HasSpeaker => cue.Speaker is not null;

    /// <summary>Short speaker label for the row: "K3" for the automatic "Konuşmacı 3", else the name.</summary>
    public string SpeakerBadge => cue.Speaker switch
    {
        null => string.Empty,
        var s when s.StartsWith("Konuşmacı ", StringComparison.Ordinal) && int.TryParse(s.AsSpan("Konuşmacı ".Length), out var n) => $"K{n}",
        var s => s.Length <= 12 ? s : s[..11] + "…",
    };

    /// <summary>The track mixes languages, so every row shows its language.</summary>
    [ObservableProperty]
    public partial bool ShowLanguage { get; set; }

    /// <summary>The line's own language; null = the track's.</summary>
    public string? Language
    {
        get => cue.Language;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? null : LanguageCodes.Primary(value);
            if (normalized == cue.Language)
            {
                return;
            }

            cue.Language = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LanguageBadge));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Badge text (TR, EN, KO); empty when the line has no language of its own.</summary>
    public string LanguageBadge => LanguageCodes.Badge(cue.Language ?? TrackLanguage);

    /// <summary>The track's language, shown for lines without one of their own.</summary>
    public string? TrackLanguage { get; init; }

    /// <summary>Replaces the reading rules (after a language change) and refreshes the checks.</summary>
    internal void SetRules(ReadingRules value)
    {
        _rules = value;
        OnReadingChanged();
    }

    public string CpsText => _rules.Cps(cue).ToString("0.0", s_tr);

    public CueIssues Issues => _rules.Evaluate(cue);

    public bool HasError => (Issues & (CueIssues.ReadingSpeedTooHigh | CueIssues.TooManyLines | CueIssues.Empty)) != 0;

    public bool HasWarning => !HasError && Issues != CueIssues.None;

    public bool CpsTooHigh => Issues.HasFlag(CueIssues.ReadingSpeedTooHigh);

    public bool CpsHigh => !CpsTooHigh && Issues.HasFlag(CueIssues.ReadingSpeedHigh);

    /// <summary>Reading speed within the target (green chip).</summary>
    public bool CpsOk => !CpsTooHigh && !CpsHigh;

    /// <summary>Human-readable list of problems for the tooltip/editor.</summary>
    public string IssuesText
    {
        get
        {
            var issues = Issues;
            var parts = new List<string>();
            if (issues.HasFlag(CueIssues.Empty))
            {
                parts.Add("Boş satır");
            }

            if (issues.HasFlag(CueIssues.ReadingSpeedTooHigh))
            {
                parts.Add($"Okuma hızı çok yüksek ({CpsText} > {_rules.MaxCps} CPS)");
            }
            else if (issues.HasFlag(CueIssues.ReadingSpeedHigh))
            {
                parts.Add($"Okuma hızı yüksek ({CpsText} > {_rules.TargetCps} CPS)");
            }

            if (issues.HasFlag(CueIssues.LineTooLong))
            {
                parts.Add($"Satır {_rules.MaxCharsPerLine} karakterden uzun");
            }

            if (issues.HasFlag(CueIssues.TooManyLines))
            {
                parts.Add($"{_rules.MaxLines} satırdan fazla");
            }

            if (issues.HasFlag(CueIssues.TooShort))
            {
                parts.Add($"{_rules.MinDuration.TotalSeconds:0.0} sn'den kısa");
            }

            if (issues.HasFlag(CueIssues.TooLong))
            {
                parts.Add($"{_rules.MaxDuration.TotalSeconds:0} sn'den uzun");
            }

            return string.Join(" · ", parts);
        }
    }

    public void SetStart(TimeSpan start) => StartInput = Timecode.Format(start);

    public void SetEnd(TimeSpan end) => EndInput = Timecode.Format(end);

    /// <summary>Sets both times at once (timeline drag); one change notification.</summary>
    public void SetTimes(TimeSpan start, TimeSpan end)
    {
        if (end <= start || (start == cue.Start && end == cue.End))
        {
            return;
        }

        var startMoved = start != cue.Start;
        cue.Start = start;
        cue.End = end;
        OnTimesChanged();
        if (startMoved)
        {
            StartChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Call after the model's times were changed directly (e.g. <c>CueEditing.Nudge</c>).</summary>
    public void NotifyTimesChanged(bool startMoved)
    {
        OnTimesChanged();
        if (startMoved)
        {
            StartChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnTimesChanged()
    {
        OnPropertyChanged(nameof(Start));
        OnPropertyChanged(nameof(End));
        OnPropertyChanged(nameof(StartText));
        OnPropertyChanged(nameof(EndText));
        OnPropertyChanged(nameof(StartInput));
        OnPropertyChanged(nameof(EndInput));
        OnPropertyChanged(nameof(DurationText));
        OnReadingChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnReadingChanged()
    {
        OnPropertyChanged(nameof(CpsText));
        OnPropertyChanged(nameof(Issues));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasWarning));
        OnPropertyChanged(nameof(CpsTooHigh));
        OnPropertyChanged(nameof(CpsHigh));
        OnPropertyChanged(nameof(CpsOk));
        OnPropertyChanged(nameof(IssuesText));
        OnPropertyChanged(nameof(TextTip));
    }

    private void OnMarksChanged()
    {
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(NeedsReview));
        OnPropertyChanged(nameof(LlmFailed));
        OnPropertyChanged(nameof(IsFlagged));
        OnPropertyChanged(nameof(IsOfInterest));
        OnPropertyChanged(nameof(MarkGlyph));
        OnPropertyChanged(nameof(MarkTip));
        OnPropertyChanged(nameof(TextTip));
        OnPropertyChanged(nameof(DoubtfulWords));
        OnPropertyChanged(nameof(HasDoubtfulWords));
    }
}
