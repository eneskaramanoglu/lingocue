using CommunityToolkit.Mvvm.Input;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Tests;

public class NextStepTests
{
    private static readonly RelayCommand s_a = new(() => { });
    private static readonly RelayCommand s_b = new(() => { });
    private static readonly RelayCommand s_c = new(() => { });

    private static string Labels(NextStep step) => string.Join(" | ", step.Actions.Select(a => a.IsPrimary ? $"[{a.Label}]" : a.Label));

    [Fact]
    public void After_a_clean_transcription_correction_comes_next()
    {
        var step = NextStep.AfterTranscription(1234, 0, 0, s_a, s_b, s_c);

        step.Text.ShouldBe("Yazıya dökme bitti: 1.234 satır.");
        Labels(step).ShouldBe("Çevir… | [Şimdi düzelt…]");
        step.Actions[^1].Go.ShouldBe(s_b);
    }

    [Fact]
    public void Doubtful_words_and_warnings_are_named()
    {
        var step = NextStep.AfterTranscription(26, 3, 2, s_a, s_b, s_c);

        step.Text.ShouldBe("Yazıya dökme bitti: 26 satır. 3 satırda emin olunmayan kelime var. 2 satırda hız ya da uzunluk uyarısı var.");
        Labels(step).ShouldBe("Uyarıları göster | Çevir… | [Şimdi düzelt…]");
    }

    [Fact]
    public void After_correction_the_changes_can_be_checked()
    {
        var step = NextStep.AfterCorrection(12, 3, 0, s_a, s_b, s_c);

        step.Text.ShouldBe("Düzeltme bitti: 12 satır değişti, 3 satır kontrolünü bekliyor.");
        Labels(step).ShouldBe("Değişenleri göster | [Çevir…]");
        Labels(NextStep.AfterCorrection(0, 0, 0, s_a, s_b, s_c)).ShouldBe("[Çevir…]");
    }

    [Fact]
    public void Failed_lines_come_before_going_on()
    {
        var step = NextStep.AfterTranslation("English", 24, 0, 2, s_a, s_b, s_c);

        step.Text.ShouldBe("Çeviri bitti (English): 24 satır, 2 satır yanıt alamadı.");
        Labels(step).ShouldBe("Dışa aktar… | [2 satırı yeniden dene]");
        step.Actions[^1].Go.ShouldBe(s_b);
    }

    [Fact]
    public void The_bar_goes_away_when_a_button_is_used()
    {
        var ran = 0;
        var vm = MainViewModel.CreateDesignInstance();
        typeof(MainViewModel).GetProperty(nameof(MainViewModel.NextStep))!.SetValue(vm, NextStep.AfterExport("film.mp4", new RelayCommand(() => ran++)));

        vm.TakeNextStepCommand.Execute(vm.NextStep!.Actions[0]);

        ran.ShouldBe(1);
        vm.NextStep.ShouldBeNull();
    }

    [Fact]
    public void A_stopped_run_offers_the_rest_or_what_comes_next()
    {
        var next = new NextStepAction("Çevir…", s_c);

        var halfway = NextStep.AfterStoppedPass("Düzeltme", 1200, 34, s_a, s_b, next);
        halfway.Text.ShouldBe("Düzeltme yarıda kaldı: 1.200 satır hazır, 34 satır kaldı.");
        Labels(halfway).ShouldBe("Geri al | [Kalan 34 satırı tamamla]");
        halfway.Actions[^1].Go.ShouldBe(s_b);

        var atTheEnd = NextStep.AfterStoppedPass("Düzeltme", 1234, 0, s_a, s_b, next);
        atTheEnd.Text.ShouldBe("Düzeltme durduruldu: bütün satırlar hazır, ama son gözden geçirme tamamlanmadı.");
        Labels(atTheEnd).ShouldBe("Geri al | [Çevir…]");
        (halfway.IsDone, atTheEnd.IsDone).ShouldBe((false, false));
        NextStep.AfterExport("film.mp4", s_a).IsDone.ShouldBeTrue();
    }
}
