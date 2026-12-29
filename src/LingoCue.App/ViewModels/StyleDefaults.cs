using LingoCue.Core.Projects;
using LingoCue.Core.Subtitles;

namespace LingoCue.App.ViewModels;

/// <summary>What "varsayılana dön" restores in the Stil panel: the values of a new project.</summary>
public sealed class StyleDefaults
{
    private static readonly SubtitleStyle s_style = new();
    private static readonly PresentationOptions s_presentation = new();

    public decimal FontSize { get; } = (decimal)s_style.FontSize;

    public decimal Spacing { get; } = (decimal)s_style.Spacing;

    public decimal Outline { get; } = (decimal)s_style.Outline;

    public decimal Shadow { get; } = (decimal)s_style.Shadow;

    public decimal BoxOpacity { get; } = StyleEditorViewModel.ToPercent(s_style.Background.Color.A);

    public decimal BoxPaddingX { get; } = (decimal)s_style.Background.PaddingX;

    public decimal BoxPaddingY { get; } = (decimal)s_style.Background.PaddingY;

    public decimal FrameWidth { get; } = (decimal)s_style.Background.FrameWidth;

    public decimal CornerRadius { get; } = (decimal)s_style.Background.CornerRadius;

    public decimal MarginV { get; } = s_style.MarginV;

    public decimal MarginL { get; } = s_style.MarginL;

    public decimal MarginR { get; } = s_style.MarginR;

    public decimal FadeIn { get; } = s_presentation.FadeInMs;

    public decimal FadeOut { get; } = s_presentation.FadeOutMs;

    public decimal SecondaryFontSize { get; } = (decimal)s_presentation.Bilingual.SecondaryStyle.FontSize;

    public decimal Gap { get; } = s_presentation.Bilingual.Gap;
}
