using System.Windows.Input;
using LingoCue.Core.Text;

namespace LingoCue.App.ViewModels;

/// <param name="Go">The command behind the button. It opens a dialog or a tab, except retrying failed lines, which sends them at once.</param>
public sealed record NextStepAction(string Label, ICommand Go, bool IsPrimary = false);

/// <summary>
/// The bar shown when a job ends: what came out of it, and buttons for what people usually do next.
/// Built by plain functions, so the wording can be tested without the main window.
/// </summary>
public sealed record NextStep(string Text, IReadOnlyList<NextStepAction> Actions)
{
    private static string Count(int n) => n.ToString("N0", TurkishText.Culture);

    public static NextStep AfterTranscription(int lines, int doubtful, int withProblems, ICommand check, ICommand correct, ICommand translate)
    {
        var text = Strings.TranscriptionDone.With(Count(lines))
                   + (doubtful > 0 ? Strings.LinesWithDoubtfulWords.With(Count(doubtful)) : string.Empty)
                   + (withProblems > 0 ? Strings.LinesWithWarnings.With(Count(withProblems)) : string.Empty);
        List<NextStepAction> actions = [];
        if (withProblems > 0)
        {
            actions.Add(new(Strings.ShowWarnings, check));
        }

        actions.Add(new(Strings.TranslateEllipsis, translate));
        actions.Add(new(Strings.CorrectNow, correct, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterCorrection(int changed, int review, int failed, ICommand showChanged, ICommand retry, ICommand translate)
    {
        var text = (changed > 0 ? Strings.CorrectionDone.With(Count(changed)) : Strings.CorrectionChangedNothing) + Rest(review, failed);
        List<NextStepAction> actions = [];
        if (changed + review > 0)
        {
            actions.Add(new(Strings.ShowChanges, showChanged));
        }

        AddLast(actions, failed, retry, new(Strings.TranslateEllipsis, translate, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterTranslation(string track, int translated, int review, int failed, ICommand showReview, ICommand retry, ICommand export)
    {
        var text = Strings.TranslationDone.With(track, Count(translated)) + Rest(review, failed);
        List<NextStepAction> actions = [];
        if (review > 0)
        {
            actions.Add(new(Strings.ShowLinesToReview, showReview));
        }

        AddLast(actions, failed, retry, new(Strings.ExportEllipsis, export, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterExport(string fileName, ICommand reveal)
        => new(Strings.ExportFinished.With(fileName), [new(Strings.ShowInFolder, reveal, IsPrimary: true)]);

    private static string Rest(int review, int failed)
        => (review > 0 ? Strings.AndLinesToReview.With(Count(review)) : string.Empty)
           + (failed > 0 ? Strings.AndLinesUnanswered.With(Count(failed)) : string.Empty) + ".";

    /// <summary>With failed lines, finishing them comes before going on.</summary>
    private static void AddLast(List<NextStepAction> actions, int failed, ICommand retry, NextStepAction next)
    {
        if (failed > 0)
        {
            actions.Add(next with { IsPrimary = false });
            actions.Add(new(Strings.RetryLines.With(Count(failed)), retry, IsPrimary: true));
        }
        else
        {
            actions.Add(next);
        }
    }
}
