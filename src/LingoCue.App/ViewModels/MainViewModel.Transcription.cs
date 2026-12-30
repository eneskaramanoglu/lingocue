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

/// <summary>Transcription: the Transkribe dialog, the run and the source track it creates.</summary>
public partial class MainViewModel
{

    [RelayCommand]
    private async Task Preferences()
    {
        var language = _settings?.Current.InterfaceLanguage;
        if (_dialogs is not null && _settings is not null && _resolver is not null && _keys is not null && _secretStore is not null && _platform is not null &&
            await _dialogs.ShowSettingsAsync(new SettingsViewModel(_settings, _resolver, _engines, new ApiKeysViewModel(_keys, _secretStore, _platform), _hardware)))
        {
            Editor?.Refresh();
            RefreshReadiness();
            StatusText = Strings.SettingsSaved;
            if (_settings.Current.InterfaceLanguage != language && Services.InterfaceCulture.NeedsRestart(_settings.Current.InterfaceLanguage))
            {
                await OfferRestartAsync();
            }
        }
    }

    /// <summary>The language is read at start-up. Asks what closing asks (exports, unsaved work), then opens the same file again.</summary>
    private async Task OfferRestartAsync()
    {
        if (_restarter is null || _dialogs is null || !await _dialogs.ConfirmAsync(Strings.RestartForLanguage, Strings.RestartForLanguageText, Strings.RestartNow, Strings.Later))
        {
            StatusText = Strings.LanguageAfterRestart;
            return;
        }

        if (!await ConfirmCloseAsync())
        {
            StatusText = Strings.LanguageAfterRestart;
            return;
        }

        if (_restarter.StartAgain(ProjectPath ?? CurrentMedia?.FilePath))
        {
            CloseWindow?.Invoke();
        }
        else
        {
            Stay();
            StatusText = Strings.LanguageAfterRestart;
        }
    }

    /// <summary>The spoken language chosen in the preferences; "auto" lets the engine find out.</summary>
    private string? PreferredSpeech => _settings is null ? null : _settings.Current.Transcription.Language ?? TranscribeDialogViewModel.AutoCode;

    /// <summary>
    /// What a new project takes its subtitles to be in until something says otherwise: the preferred speech, or
    /// with automatic detection the language of the app.
    /// </summary>
    private string NewProjectLanguage => _settings?.Current.Transcription.Language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    [RelayCommand(CanExecute = nameof(CanTranscribe))]
    private async Task Transcribe()
    {
        if (_dialogs is null || Project is not { } project || CurrentMedia is not { } media)
        {
            return;
        }

        var options = await _dialogs.AskTranscribeOptionsAsync(new TranscribeDialogViewModel(_engines, project, media.Duration, _lastEngineId ?? _settings?.Current.Transcription.DefaultEngine, _lastLanguage ?? PreferredSpeech, media.SizeBytes));
        if (options is null)
        {
            return;
        }

        _lastEngineId = options.Engine.Id;
        _lastLanguage = options.Language ?? TranscribeDialogViewModel.AutoCode;
        AsrRun run;
        if (options.CachedRun is { } cached)
        {
            run = cached;
        }
        else
        {
            var result = await RunTranscriptionAsync(project, options, media);
            if (result is null)
            {
                SuggestFinishing(project, options, media);
                return;
            }

            var beginning = options.Unfinished;

            run = new AsrRun
            {
                Engine = result.Engine,
                Model = result.Model,
                Language = options.Language,
                DetectedLanguage = result.DetectedLanguage,
                Diarized = options.Diarize,
                SpeakerCount = options.SpeakerCount,
                Overlaps = [.. result.Overlaps ?? []],
                Elapsed = result.Elapsed + (beginning?.Elapsed ?? TimeSpan.Zero),
                CostUsd = result.EstimatedCostUsd + (beginning?.CostUsd ?? 0),
                Words = [.. result.Words],
            };
            project.AsrRuns.Add(run);
            RemoveUnfinished(project, options, media);
            StatusText = Strings.RecognitionFinished.With(run.Words.Count, run.Elapsed, result.Device) +
                         (result.EstimatedCostUsd is > 0 ? Strings.RunCost.With(result.EstimatedCostUsd) : string.Empty);
        }

        AddTrackFromAsr(project, run, options.Engine.DisplayName);
    }

    private async Task<TranscriptionResult?> RunTranscriptionAsync(Project project, TranscribeOptions options, MediaInfo media)
    {
        using var cts = new CancellationTokenSource();
        BeginJob(cts);
        var progress = new Progress<TranscriptionProgress>(p =>
        {
            Progress = p.Fraction;
            StatusText = $"{StageText(p.Stage)} {CoreStrings.Percent.With(p.Fraction * 100)}{(p.Detail is null ? string.Empty : " · " + p.Detail)}";
        });

        // Both report to this thread in order, so every part is in the project before the run ends here.
        var parts = new Progress<RecognizedPart>(part => KeepPart(project, options, media, part));
        var beginning = options.Unfinished is { } u ? new RecognizedPart(u.FinishedUntil, u.FinishedParts, u.Words, u.Elapsed, u.CostUsd) : null;

        try
        {
            var settings = _settings?.Current.Transcription;
            var beam = settings?.BeamSearch ?? (_hardware is not null && HardwareAdvisor.Advise(_hardware.Read()).BeamSearch);
            var hints = settings?.UseGlossaryHints != false ? AsrReview.SpellingHints(project.Glossary) : null;
            var request = new TranscriptionRequest(media.FilePath, media.Duration, options.Language, options.ModelId, options.Diarize, beam, hints,
                UseNeuralEngine: settings?.UseNeuralEngine == true, SpeakerCount: options.SpeakerCount, Beginning: beginning, OnPart: parts);

            // Native inference is CPU/GPU heavy; keep it off the UI thread.
            return await Task.Run(() => options.Engine.TranscribeAsync(request, progress, cts.Token), cts.Token);
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.TranscriptionCanceled;
        }
        catch (TranscriptionException ex)
        {
            LogFailed(ex, media.FilePath);
            ErrorText = ex.Remedy is null ? Strings.TranscriptionFailedBecause.With(ex.Message) : $"{ex.Remedy} ({ex.Message})";
            StatusText = Strings.TranscriptionFailed;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or Media.Audio.AudioExtractionException or MediaToolNotFoundException)
        {
            LogFailed(ex, media.FilePath);
            ErrorText = ex is MediaToolNotFoundException ? FfmpegMissingMessage : Strings.TranscriptionFailedBecause.With(ex.Message);
            StatusText = Strings.TranscriptionFailed;
        }
        finally
        {
            EndJob();
        }

        return null;
    }

    /// <summary>A finished part goes into the project, and its recovery copy, while the next one is still running.</summary>
    private void KeepPart(Project project, TranscribeOptions options, MediaInfo media, RecognizedPart part)
    {
        RemoveUnfinished(project, options, media);
        project.UnfinishedRuns.Add(new UnfinishedRun
        {
            Engine = options.Engine.Id,
            Model = options.ModelId,
            Language = options.Language,
            Diarized = options.Diarize,
            MediaDuration = media.Duration,
            MediaBytes = media.SizeBytes,
            FinishedUntil = part.Until,
            FinishedParts = part.Parts,
            Elapsed = part.Elapsed,
            CostUsd = part.CostUsd,
            Words = [.. part.Words],
        });
        MarkDirty();
        KeepResult();
    }

    private static UnfinishedRun? UnfinishedOf(Project project, TranscribeOptions options, MediaInfo media)
        => project.FindUnfinishedRun(options.Engine.Id, options.ModelId, options.Language, options.Diarize, media.Duration, media.SizeBytes);

    private static void RemoveUnfinished(Project project, TranscribeOptions options, MediaInfo media)
    {
        while (UnfinishedOf(project, options, media) is { } old)
        {
            project.UnfinishedRuns.Remove(old);
        }
    }

    /// <summary>The run stopped: with finished parts, the Transkribe window goes on from them.</summary>
    private void SuggestFinishing(Project project, TranscribeOptions options, MediaInfo media)
    {
        if (UnfinishedOf(project, options, media) is { } left)
        {
            NextStep = NextStep.AfterStoppedTranscription(left.FinishedUntil, left.Remaining, TranscribeCommand);
        }
    }

    private void AddTrackFromAsr(Project project, AsrRun run, string engineName)
    {
        var (track, doubtful) = AsrTracks.Add(project, run, engineName);
        RefreshTracks();
        MarkDirty();
        KeepResult();
        RefreshPreview(immediate: true);
        StatusText += Strings.LinesCreated.With(track.Cues.Count, track.Name) + (doubtful > 0 ? Strings.LinesMarkedForReview.With(doubtful) : string.Empty);
        SuggestAfterTranscription(track, doubtful);
    }

    private static string StageText(TranscriptionStage stage) => stage switch
    {
        TranscriptionStage.Preparing => Strings.Preparing,
        TranscriptionStage.DownloadingModel => Strings.DownloadingTheModel,
        TranscriptionStage.ExtractingAudio => Strings.ExtractingTheAudio,
        TranscriptionStage.Uploading => Strings.Loading,
        TranscriptionStage.Recognizing => Strings.RecognizingSpeech,
        TranscriptionStage.SeparatingSpeakers => Strings.TellingSpeakersApart,
        _ => Strings.Finishing,
    };

    partial void OnSelectedTrackChanged(SubtitleTrack? value)
    {
        // RefreshTracks loads the editor itself.
        if (value is null || Project is null || _syncingTracks)
        {
            return;
        }

        Project.ActiveTrackId = value.Id;
        Editor?.Load(value, SourceOf(value));
        StyleEditor?.Load(Project, value, ProjectPath);
        RefreshPreview(immediate: true);
    }

    private bool _syncingTracks;
}
