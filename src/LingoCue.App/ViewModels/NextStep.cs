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
        var text = $"Yazıya dökme bitti: {Count(lines)} satır."
                   + (doubtful > 0 ? $" {Count(doubtful)} satırda emin olunmayan kelime var." : string.Empty)
                   + (withProblems > 0 ? $" {Count(withProblems)} satırda hız ya da uzunluk uyarısı var." : string.Empty);
        List<NextStepAction> actions = [];
        if (withProblems > 0)
        {
            actions.Add(new("Uyarıları göster", check));
        }

        actions.Add(new("Çevir…", translate));
        actions.Add(new("Şimdi düzelt…", correct, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterCorrection(int changed, int review, int failed, ICommand showChanged, ICommand retry, ICommand translate)
    {
        var text = (changed > 0 ? $"Düzeltme bitti: {Count(changed)} satır değişti" : "Düzeltme bitti: değişen satır yok") + Rest(review, failed);
        List<NextStepAction> actions = [];
        if (changed + review > 0)
        {
            actions.Add(new("Değişenleri göster", showChanged));
        }

        AddLast(actions, failed, retry, new("Çevir…", translate, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterTranslation(string track, int translated, int review, int failed, ICommand showReview, ICommand retry, ICommand export)
    {
        var text = $"Çeviri bitti ({track}): {Count(translated)} satır" + Rest(review, failed);
        List<NextStepAction> actions = [];
        if (review > 0)
        {
            actions.Add(new("Bekleyenleri göster", showReview));
        }

        AddLast(actions, failed, retry, new("Dışa aktar…", export, IsPrimary: true));
        return new(text, actions);
    }

    public static NextStep AfterExport(string fileName, ICommand reveal)
        => new($"Dışa aktarma bitti: {fileName}", [new("Klasörde göster", reveal, IsPrimary: true)]);

    private static string Rest(int review, int failed)
        => (review > 0 ? $", {Count(review)} satır kontrolünü bekliyor" : string.Empty)
           + (failed > 0 ? $", {Count(failed)} satır yanıt alamadı" : string.Empty) + ".";

    /// <summary>With failed lines, finishing them comes before going on.</summary>
    private static void AddLast(List<NextStepAction> actions, int failed, ICommand retry, NextStepAction next)
    {
        if (failed > 0)
        {
            actions.Add(next with { IsPrimary = false });
            actions.Add(new($"{Count(failed)} satırı yeniden dene", retry, IsPrimary: true));
        }
        else
        {
            actions.Add(next);
        }
    }
}
