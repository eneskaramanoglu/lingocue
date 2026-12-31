using LingoCue.App.Services;
using LingoCue.App.ViewModels;
using LingoCue.Core.Projects;
using LingoCue.Core.Settings;
using LingoCue.Core.Subtitles;
using LingoCue.Llm.Tests;
using LingoCue.Transcription;
using LingoCue.Transcription.Gemini;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace LingoCue.App.Tests;

/// <summary>Paid work that stopped halfway: what was finished is kept, and finishing it sends only the rest.</summary>
public sealed class StoppedRunTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lingocue-stopped-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Video(string name = "çekim.mp4")
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, "not a real video; the probe is a stand-in");
        return path;
    }

    private static async Task<Task> TranscribeAsync(RunningApp app, int finishedParts)
    {
        var running = app.Main.TranscribeCommand.ExecuteAsync(null);
        for (var part = 1; part <= finishedParts; part++)
        {
            app.Engine.FinishPart();
            await RunningApp.Until(() => app.Main.Project!.UnfinishedRuns is [{ } run] && run.FinishedParts == part);
        }

        return running;
    }

    // ---------------------------------------------------------------- transcription

    [Fact]
    public Task A_failed_transcription_goes_on_where_it_stopped() => Headless.Run(async () =>
    {
        using var app = new RunningApp(_folder);
        await app.Main.OpenFileAsync(Video());
        var running = await TranscribeAsync(app, finishedParts: 2);
        app.Engine.FailPart();
        await running;

        app.Main.ErrorText.ShouldBe("Kota doldu. (429)");
        app.Main.NextStep!.Text.ShouldBe("Yazıya dökme yarıda kaldı. İlk 0:00:40 hazır ve projede; devam ederseniz yalnızca kalan 0:00:20 gönderilir.");
        app.Main.Project!.AsrRuns.ShouldBeEmpty();
        app.Main.Editor!.Cues.ShouldBeEmpty();
        app.Main.IsDirty.ShouldBeTrue();

        app.Engine.FinishPart();
        app.Main.TakeNextStepCommand.Execute(app.Main.NextStep.Actions.ShouldHaveSingleItem());
        await RunningApp.Until(() => app.Main.IsIdle && app.Main.Project.AsrRuns.Count == 1);

        app.Engine.Sent.ShouldBe([1, 2, 3, 3]);
        var run = app.Main.Project.AsrRuns[0];
        run.Words.Select(w => w.Text).ShouldBe(["Bölüm1.", "Bölüm2.", "Bölüm3."]);
        run.CostUsd.ShouldBe(0.3m);
        run.Elapsed.ShouldBe(TimeSpan.FromSeconds(3));
        app.Main.StatusText.ShouldContain("~0,100 $"); // this run alone
        app.Main.Project.UnfinishedRuns.ShouldBeEmpty();
        app.Main.Editor.Cues.ShouldNotBeEmpty();
    });

    [Fact]
    public Task A_canceled_transcription_can_also_start_again() => Headless.Run(async () =>
    {
        using var app = new RunningApp(_folder);
        await app.Main.OpenFileAsync(Video());
        var running = await TranscribeAsync(app, finishedParts: 1);
        app.Main.CancelJobCommand.Execute(null);
        await running;
        app.Main.ErrorText.ShouldBeNull();
        app.Main.NextStep.ShouldNotBeNull();

        app.Dialogs.Transcribing = window =>
        {
            window.HasUnfinishedRun.ShouldBeTrue();
            window.GoOn = false;
        };
        app.Engine.Finish();
        await app.Main.TranscribeCommand.ExecuteAsync(null);

        app.Engine.Sent.ShouldBe([1, 2, 1, 2, 3]);
        app.Main.Project!.AsrRuns.ShouldHaveSingleItem().CostUsd.ShouldBe(0.3m);
        app.Main.Project.UnfinishedRuns.ShouldBeEmpty();
    });

    [Fact]
    public Task Finished_parts_survive_a_crash_during_the_run() => Headless.Run(async () =>
    {
        using (var app = new RunningApp(_folder))
        {
            await app.Main.OpenFileAsync(Video());
            _ = await TranscribeAsync(app, finishedParts: 2);
            app.Main.IsBusy.ShouldBeTrue();
        }

        using var next = new RunningApp(_folder);
        (await next.Main.OfferRecoveryAsync()).ShouldBeTrue();
        next.Engine.Finish();
        await next.Main.TranscribeCommand.ExecuteAsync(null);
        next.Engine.Sent.ShouldBe([3]);
        next.Main.Project!.AsrRuns.ShouldHaveSingleItem().Words.Count.ShouldBe(3);
    });

    [Fact]
    public Task Finished_parts_are_saved_with_the_project() => Headless.Run(async () =>
    {
        var file = Path.Combine(_folder, "belgesel.lingocue");
        using (var app = new RunningApp(_folder))
        {
            await ProjectSerializer.SaveAsync(new Project { VideoPath = Video() }, file);
            await app.Main.OpenFileAsync(file);
            var running = await TranscribeAsync(app, finishedParts: 1);

            // Closing stops the run, then asks about the part that is finished.
            app.Dialogs.Unsaved = UnsavedChangesChoice.Save;
            (await app.Main.ConfirmCloseAsync()).ShouldBeTrue();
            app.Dialogs.Confirmations.ShouldBe(["İşlem sürüyor"]);
            app.Dialogs.UnsavedQuestions.ShouldBe(1);
            await running;
        }

        using var next = new RunningApp(_folder);
        await next.Main.OpenFileAsync(file);
        next.Main.IsDirty.ShouldBeFalse();
        next.Engine.Finish();
        await next.Main.TranscribeCommand.ExecuteAsync(null);
        next.Engine.Sent.ShouldBe([2, 3]);
    });

    [Fact]
    public Task The_window_opens_with_the_stopped_run_and_asks_for_the_rest_only() => Headless.Run(() =>
    {
        var hour = TimeSpan.FromMinutes(60) + TimeSpan.FromTicks(7); // ffprobe is finer than what a project stores
        var project = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(new Project
        {
            UnfinishedRuns =
            {
                new UnfinishedRun
                {
                    Engine = "gemini", Model = GeminiTranscribeEngine.ModelId, Language = "de", Diarized = true,
                    MediaDuration = hour, MediaBytes = 42, FinishedUntil = TimeSpan.FromMinutes(40), FinishedParts = 2,
                },
            },
        }));
        var engines = (ITranscriptionEngine[])[new PaidEngine(), new GeminiTranscribeEngine(null!, null!, () => "key", NullLogger<GeminiTranscribeEngine>.Instance)];

        var window = new TranscribeDialogViewModel(engines, project, hour, "paid", "tr", mediaBytes: 42);
        window.SelectedEngine!.Id.ShouldBe("gemini");
        window.EffectiveLanguage.ShouldBe("de");
        window.Diarize.ShouldBeTrue();
        window.UnfinishedRunText.ShouldContain("İlk 0:40:00 projede kayıtlı; yalnızca kalan 0:20:00 gönderilir.");
        window.ModelInfo.ShouldContain("Kalan bölüm için tahmini maliyet: ~0,100 $");
        window.BuildResult()!.Unfinished.ShouldBe(project.UnfinishedRuns[0]);

        window.GoOn = false;
        window.ModelInfo.ShouldContain("Bu video için tahmini maliyet: ~0,300 $");
        window.BuildResult()!.Unfinished.ShouldBeNull();

        window.GoOn = true;
        window.Diarize = false; // other settings are another run
        window.HasUnfinishedRun.ShouldBeFalse();
        window.BuildResult()!.Unfinished.ShouldBeNull();

        // Another recording in the same project, and speech that was recognized in another way since.
        new TranscribeDialogViewModel(engines, project, hour, "paid", "tr", mediaBytes: 43).SelectedEngine!.Id.ShouldBe("paid");
        project.AsrRuns.Add(new AsrRun { Engine = "paid", Model = "m" });
        new TranscribeDialogViewModel(engines, project, hour, "paid", "tr", mediaBytes: 42).SelectedEngine!.Id.ShouldBe("paid");
        return Task.CompletedTask;
    });

    // ---------------------------------------------------------------- correction and translation

    private const int Lines = 90; // three batches

    /// <summary>An open project whose settings name one engine, while the run is started with another.</summary>
    private async Task<RunningApp> WithLinesAsync(Action<Project>? change = null)
    {
        var project = new Project();
        for (var i = 1; i <= Lines; i++)
        {
            project.EnsureActiveTrack().AddCue(TimeSpan.FromSeconds(i * 4), TimeSpan.FromSeconds((i * 4) + 3), $"satır {i}");
        }

        change?.Invoke(project);

        var file = Path.Combine(_folder, "belgesel.lingocue");
        await ProjectSerializer.SaveAsync(project, file);
        var app = new RunningApp(_folder);
        app.Settings.Save(app.Settings.Current with { Llm = new LlmSettings { Provider = "usual", FastModel = "usual-model" } });
        await app.Main.OpenFileAsync(file);
        app.Dialogs.Correction = new CorrectOptions("chosen-model", Reflect: false, RefreshContext: false, UseQualityModel: false, "chosen");
        app.Dialogs.Translation = new TranslateOptions(app.Main.Project!.ActiveTrack!, ["en", "de"], "chosen-model", Reflect: false, RefreshContext: false, "chosen");
        return app;
    }

    private static ChatResponse Corrected(IReadOnlyList<ChatMessage> messages) => FakeChatClient.Echo(messages, (_, text) => text.Replace("satır", "Satır", StringComparison.Ordinal) + ".");

    private static int Unanswered(RunningApp app) => app.Main.Project!.ActiveTrack!.Cues.Count(c => c.Marks.HasFlag(CueMarks.LlmFailed));

    [Fact]
    public Task A_canceled_correction_keeps_its_lines_and_finishes_with_the_same_engine() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync();
        app.Chosen.Answer = (messages, call) =>
        {
            if (call == 3) // the context, then the second batch
            {
                app.Main.CancelJobCommand.Execute(null);
                throw new OperationCanceledException();
            }

            return Corrected(messages);
        };

        await app.Main.CorrectCommand.ExecuteAsync(null);

        app.Main.NextStep!.Text.ShouldBe("Düzeltme yarıda kaldı: 30 satır hazır, 60 satır kaldı.");
        app.Main.NextStep.Actions.Select(a => a.Label).ShouldBe(["Geri al", "Kalan 60 satırı tamamla"]);
        app.Main.ErrorText.ShouldBeNull();
        app.Main.Project!.ActiveTrack!.Kind.ShouldBe(TrackKind.Corrected);
        app.Main.Project.ActiveTrack.Cues[0].Text.ShouldBe("Satır 1.");
        app.Main.Project.ActiveTrack.Cues[^1].Text.ShouldBe("satır 90");
        Unanswered(app).ShouldBe(60);

        app.Chosen.Answer = (messages, _) => Corrected(messages);
        app.Chosen.Sent.Clear();
        app.Main.TakeNextStepCommand.Execute(app.Main.NextStep.Actions[^1]);
        await RunningApp.Until(() => app.Main.IsIdle && Unanswered(app) == 0);

        app.Chosen.Sent.SelectMany(ids => ids).ShouldBe(Enumerable.Range(31, 60), ignoreOrder: true);
        app.Chosen.Models.ShouldBe(["chosen-model", "chosen-model"]);
        app.Usual.Models.ShouldBeEmpty();
        app.Main.Project.Tracks.Count.ShouldBe(2);
        app.Main.Project.ActiveTrack.Cues[^1].Text.ShouldBe("Satır 90.");
    });

    [Fact]
    public Task Other_settings_since_then_decide_what_finishes_the_lines() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync();
        app.Chosen.Answer = (messages, call) => call == 3 ? throw new InvalidOperationException("the key was refused") : Corrected(messages);
        await app.Main.CorrectCommand.ExecuteAsync(null);
        app.Main.ErrorText.ShouldBe("Düzeltme başarısız: the key was refused");
        Unanswered(app).ShouldBe(30); // only the refused batch

        app.Settings.Save(app.Settings.Current with { Llm = app.Settings.Current.Llm with { FastModel = "another-model" } });
        app.Usual.Answer = (messages, _) => Corrected(messages);
        await app.Main.RetryFailedLinesCommand.ExecuteAsync(null);

        Unanswered(app).ShouldBe(0);
        app.Usual.Models.ShouldBe(["another-model"]);
    });

    [Fact]
    public Task Undo_takes_the_lines_of_a_stopped_translation_out_again() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync();
        app.Chosen.Answer = (messages, call) =>
        {
            if (call == 4)
            {
                app.Main.CancelJobCommand.Execute(null);
                throw new OperationCanceledException();
            }

            return FakeChatClient.Echo(messages, (id, _) => $"line {id}");
        };

        await app.Main.TranslateCommand.ExecuteAsync(null);

        app.Main.NextStep!.Text.ShouldBe("Çeviri yarıda kaldı: 60 satır hazır, 30 satır kaldı.");
        app.Main.Project!.Tracks.Count.ShouldBe(2); // the second language did not start
        app.Main.TakeNextStepCommand.Execute(app.Main.NextStep.Actions[0]);
        app.Main.Project.Tracks.ShouldHaveSingleItem();
        app.Main.IsDirty.ShouldBeFalse();
    });

    [Fact]
    public Task A_context_that_was_worked_out_is_kept_when_nothing_else_was_finished() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync();
        app.Chosen.Answer = (_, _) => throw new InvalidOperationException("the key was refused");

        await app.Main.CorrectCommand.ExecuteAsync(null);

        app.Main.NextStep.ShouldBeNull();
        app.Main.StatusText.ShouldBe("Düzeltme başarısız");
        app.Main.Project!.Tracks.ShouldHaveSingleItem();
        app.Main.Project.Context.Summary.ShouldBe("Gezi.");
        app.Main.IsDirty.ShouldBeTrue();
    });

    [Fact]
    public Task A_stopped_plan_goes_on_with_the_lines_it_still_lacks() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync(project =>
        {
            project.ActiveTrack!.Language = "tr";
            project.Presentation = project.Presentation with { Plan = new SubtitlePlan { Enabled = true }.With(new LanguageRule { Language = "tr", Top = PlanLine.TranslationTo("en") }) };
        });
        app.Usual.Answer = (messages, call) =>
        {
            if (call == 3)
            {
                app.Main.CancelJobCommand.Execute(null);
                throw new OperationCanceledException();
            }

            return FakeChatClient.Echo(messages, (id, _) => $"line {id}");
        };

        await app.Main.StyleEditor!.FillPlanTranslations!();
        app.Main.Project!.Tracks[^1].Cues.Count.ShouldBe(30);
        app.Main.StatusText.ShouldBe("Plan için 30 satır çevrildi, 60 satır yanıt alamadı; tekrar deneyebilirsiniz.");
        app.Main.IsDirty.ShouldBeTrue();

        app.Usual.Sent.Clear();
        app.Usual.Answer = (messages, _) => FakeChatClient.Echo(messages, (id, _) => $"line {id}");
        await app.Main.StyleEditor.FillPlanTranslations();
        app.Usual.Sent.SelectMany(ids => ids).ShouldBe(Enumerable.Range(31, 60), ignoreOrder: true);
        app.Main.Project.Tracks[^1].Cues.Count.ShouldBe(Lines);
    });

    [Fact]
    public Task Closing_during_a_correction_asks_about_the_finished_lines() => Headless.Run(async () =>
    {
        using var app = await WithLinesAsync();
        var closing = Task.FromResult(true);
        app.Chosen.Answer = (messages, call) =>
        {
            if (call == 3)
            {
                closing = app.Main.ConfirmCloseAsync();
                throw new OperationCanceledException();
            }

            return Corrected(messages);
        };
        app.Dialogs.Unsaved = UnsavedChangesChoice.Save;

        await app.Main.CorrectCommand.ExecuteAsync(null);
        (await closing).ShouldBeTrue();

        app.Dialogs.UnsavedQuestions.ShouldBe(1);
        var saved = await ProjectSerializer.LoadAsync(Path.Combine(_folder, "belgesel.lingocue"));
        saved.Tracks[^1].Cues[0].Text.ShouldBe("Satır 1.");
    });
}
