using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.Playback;
using LingoCue.App.Services;
using LingoCue.Core;
using LingoCue.Core.Fonts;
using LingoCue.Core.Formats;
using LingoCue.Core.Platform;
using LingoCue.Core.Projects;
using LingoCue.Core.Security;
using LingoCue.Core.Segmentation;
using LingoCue.Core.Settings;
using LingoCue.Core.Subtitles;
using LingoCue.Core.Time;
using LingoCue.Infrastructure.Security;
using LingoCue.Llm;
using LingoCue.Llm.Pipeline;
using LingoCue.Llm.Providers;
using LingoCue.Media;
using LingoCue.Media.Probing;
using LingoCue.Media.Rendering;
using LingoCue.Media.Tools;
using LingoCue.Transcription;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LingoCue.App.ViewModels;

/// <summary>Tracks, glossary, correction, translation and retrying failed lines.</summary>
public partial class MainViewModel
{
    /// <summary>What made each track in this session, so that finishing it later does not quietly go to another engine.</summary>
    private readonly Dictionary<Guid, PassEngine> _passEngines = [];

    /// <param name="Settings">The settings then. Changing them since is a wish for something else.</param>
    private sealed record PassEngine(string ModelId, string? ProviderId, bool Reflect, LlmSettings Settings);

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ManageTracks()
    {
        if (_dialogs is null || Project is not { } project)
        {
            return;
        }

        var tracks = new TracksViewModel(project, _dialogs);
        await _dialogs.ShowTracksAsync(tracks);
        if (tracks.Changed)
        {
            project.EnsureActiveTrack();
            RefreshTracks();
            MarkDirty();
            RefreshPreview(immediate: true);
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task EditGlossary()
    {
        if (_dialogs is not null && Project is { } project && await _dialogs.EditGlossaryAsync(new GlossaryViewModel(project)))
        {
            MarkDirty();
            StatusText = Strings.GlossaryUpdated.With(project.Glossary.Count);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCorrect))]
    private async Task Correct()
    {
        if (_dialogs is null || _resolver is null || _settings is null || _loggers is null ||
            Project is not { } project || project.ActiveTrack is not { Cues.Count: > 0 } source)
        {
            return;
        }

        var choice = await _dialogs.AskCorrectOptionsAsync(new CorrectDialogViewModel(_resolver, _settings.Current, project, source));
        if (choice is not null)
        {
            await RunTrackPassAsync(project, source, TrackPassKind.Correction, choice.ModelId, choice.Reflect, choice.RefreshContext, targetLanguage: null, providerId: choice.ProviderId);
        }
    }

    private bool CanTranslate => IsIdle && Project is { } p && p.Tracks.Any(t => t.Cues.Count > 0);

    /// <summary>The active track is a correction or translation with lines the model did not finish.</summary>
    private bool CanRetryFailed => IsIdle && Project?.ActiveTrack is { Kind: TrackKind.Corrected or TrackKind.Translation } t &&
                                   SourceOf(t) is not null && t.Cues.Any(c => c.Marks.HasFlag(CueMarks.LlmFailed));

    /// <summary>
    /// Sends only the failed lines of the active corrected/translated track again (e.g. after a free tier
    /// timed out) and fills them in; finished lines are not paid for twice.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRetryFailed))]
    private async Task RetryFailedLines()
    {
        if (_resolver is null || _settings is null || Project is not { ActiveTrack: { } target } project || SourceOf(target) is not { } source)
        {
            return;
        }

        var ids = target.Cues.Where(c => c.Marks.HasFlag(CueMarks.LlmFailed) && c.SourceCueId is not null)
            .Select(c => c.SourceCueId!.Value).ToHashSet();
        if (!_passEngines.TryGetValue(target.Id, out var engine) || engine.Settings != _settings.Current.Llm)
        {
            try
            {
                engine = new PassEngine(await _resolver.ResolveAsync(_settings.Current.Llm), ProviderId: null, Reflect: false, _settings.Current.Llm);
            }
            catch (LlmException ex)
            {
                ErrorText = ex.Remedy ?? ex.Message;
                return;
            }
        }

        var kind = target.Kind == TrackKind.Translation ? TrackPassKind.Translation : TrackPassKind.Correction;
        await RunTrackPassAsync(project, source, kind, engine.ModelId, engine.Reflect, refreshContext: false,
            kind == TrackPassKind.Translation ? target.Language : null, runLabel: Strings.FailedLines.With(ids.Count), onlySourceCueIds: ids, providerId: engine.ProviderId,
            onResult: result =>
            {
                var (fixedCount, stillFailed) = TrackPassRunner.MergeInto(target, result.Pipeline);
                Editor?.Rebuild(Editor.SelectedCue?.Model.Id);
                MarkDirty();
                KeepResult();
                RefreshPreview(immediate: true);
                StatusText = stillFailed == 0 ? Strings.LinesCompleted.With(fixedCount)
                    : result.Pipeline.StoppedBy is null ? Strings.LinesPartlyCompleted.With(fixedCount, stillFailed)
                    : Strings.LinesCompletedOthersLeft.With(fixedCount, stillFailed);
            });
        RetryFailedLinesCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Translates a track (by default the latest corrected one) into a new track with the same timing.</summary>
    [RelayCommand(CanExecute = nameof(CanTranslate))]
    private async Task Translate()
    {
        if (_dialogs is null || _resolver is null || _settings is null || Project is not { } project)
        {
            return;
        }

        var choice = await _dialogs.AskTranslateOptionsAsync(new TranslateDialogViewModel(_resolver, _settings.Current, project));
        if (choice is null)
        {
            return;
        }

        // One run per language, in order; the video context is extracted at most once; a failure or cancel stops the rest.
        var count = choice.TargetLanguages.Count;
        for (var i = 0; i < count; i++)
        {
            var label = count > 1 ? $"{LanguageNames.Of(choice.TargetLanguages[i])} {i + 1}/{count}" : null;
            if (!await RunTrackPassAsync(project, choice.Source, TrackPassKind.Translation, choice.ModelId, choice.Reflect,
                    choice.RefreshContext && i == 0, choice.TargetLanguages[i], label, providerId: choice.ProviderId))
            {
                break;
            }
        }
    }

    /// <param name="runLabel">Shown in the status while several runs are queued (e.g. "Korece 2/2").</param>
    /// <returns>True when the run got to the end. One that stopped earlier still hands over the lines it had finished.</returns>
    private async Task<bool> RunTrackPassAsync(
        Project project, SubtitleTrack source, TrackPassKind kind, string modelId, bool reflect, bool refreshContext, string? targetLanguage,
        string? runLabel = null, IReadOnlySet<int>? onlySourceCueIds = null, Action<TrackPassResult>? onResult = null, string? providerId = null)
    {
        if (_resolver is null || _settings is null || _loggers is null)
        {
            return false;
        }

        var settings = _settings.Current;
        var provider = _resolver.ProviderFor(providerId ?? settings.Llm.Provider);
        var options = PassPlanning.Options(settings, local: provider.Id == OllamaProvider.ProviderId, reflect, targetLanguage ?? source.Language);
        var request = new TrackPassRequest(project, source, kind, options, refreshContext, settings.Llm.KeepCircumflex, targetLanguage, onlySourceCueIds);
        var verb = kind == TrackPassKind.Correction ? CoreStrings.Correction : CoreStrings.Translation;

        var context = project.Context;
        using var cts = new CancellationTokenSource();
        BeginJob(cts);
        var progress = new Progress<PipelineProgress>(p =>
        {
            Progress = p.Fraction;
            StatusText = $"{(kind == TrackPassKind.Correction ? Strings.Correcting : Strings.Translating)}{(runLabel is null ? string.Empty : $" · {runLabel}")} ({modelId}) · {p.Stage} {p.Done}/{p.Total}";
        });

        try
        {
            using var client = provider.CreateChatClient(modelId);
            var result = await new TrackPassRunner(client, _loggers).RunAsync(request, progress, cts.Token);
            (onResult ?? (r => AddPassTrack(project, r, kind, new PassEngine(modelId, provider.Id, reflect, settings.Llm))))(result);
            if (result.Pipeline.StoppedBy is not { } reason)
            {
                return true;
            }

            if (reason is not OperationCanceledException)
            {
                ErrorText = PassProblem(reason, verb, modelId);
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.PassCanceled.With(verb);
        }
#pragma warning disable CA1031 // The provider SDK throws its own exception types; any failure is shown and the source track is untouched.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ErrorText = PassProblem(ex, verb, modelId);
            StatusText = Strings.PassFailed.With(verb);
        }
        finally
        {
            if (!ReferenceEquals(project.Context, context))
            {
                // Worked out by this run and paid for, also when nothing else was finished.
                MarkDirty();
                KeepResult();
            }

            EndJob();
        }

        return false;
    }

    private string PassProblem(Exception ex, string verb, string modelId)
    {
        LogFailed(ex, modelId);
        return ex is LlmException { Remedy: { } remedy } ? $"{remedy} ({ex.Message})" : Strings.PassFailedBecause.With(verb, ex.Message);
    }

    private void AddPassTrack(Project project, TrackPassResult result, TrackPassKind kind, PassEngine engine)
    {
        var track = result.Track;
        _passEngines[track.Id] = engine;
        var (total, changed, review, failed) = PassPlanning.AddTrack(project, result, kind, _fontCatalog, FontCatalog.ProjectFontDirectory(ProjectPath));
        RefreshTracks();
        MarkDirty();
        KeepResult();
        RefreshPreview(immediate: true);

        var usage = result.TotalUsage;
        var price = _resolver?.ProviderFor(engine.ProviderId).PriceFor(engine.ModelId);
        var cost = price is null ? string.Empty : Strings.PassCost.With(price.Cost(usage));
        // Tokens Gemini served from its prompt cache (the same system prompt, context and glossary in every batch).
        var cached = usage.CachedInputTokens > 0
            ? Strings.PassCachedTokens.With(usage.CachedInputTokens) +
              (price is { } p && p.CacheSavings(usage) > 0 ? Strings.CacheSaving.With(p.CacheSavings(usage)) : string.Empty)
            : string.Empty;
        cost += cached;
        if (result.Pipeline.StoppedBy is not null)
        {
            var (verb, next) = kind == TrackPassKind.Correction
                ? (CoreStrings.Correction, new NextStepAction(Strings.TranslateEllipsis, TranslateCommand))
                : (CoreStrings.Translation, new NextStepAction(Strings.ExportEllipsis, ExportCommand));
            NextStep = NextStep.AfterStoppedPass(verb, total - failed, failed, UndoCommand, RetryFailedLinesCommand, next);
            StatusText = NextStep.Text + cost;
            return;
        }

        var suggestions = result.NewGlossarySuggestions > 0 ? Strings.PassSuggestions.With(result.NewGlossarySuggestions) : string.Empty;
        var counts = kind == TrackPassKind.Correction
            ? Strings.CorrectionCounts.With(changed, review, failed)
            : Strings.TranslationCounts.With(total - failed, review, failed);
        StatusText = Strings.PassFinished.With(kind == TrackPassKind.Correction ? CoreStrings.Correction : CoreStrings.Translation, track.Name, counts, usage.InputTokens, usage.OutputTokens, cost, suggestions);
        NextStep = kind == TrackPassKind.Correction
            ? NextStep.AfterCorrection(changed, review, failed, new RelayCommand(ShowLinesToReview), RetryFailedLinesCommand, TranslateCommand)
            : NextStep.AfterTranslation(track.Name, total - failed, review, failed, new RelayCommand(ShowLinesToReview), RetryFailedLinesCommand, ExportCommand);
        if (failed > 0)
        {
            ErrorText = Strings.LinesNotProcessed.With(failed) +
                        (_settings?.Current.Llm.FreeTier == true ? "." : Strings.FreeKeyHint);
        }
    }
}
