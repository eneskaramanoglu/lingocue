namespace LingoCue.Media.Tests;

public class SupportedMediaTests
{
    [Theory]
    [InlineData("a.mp4", true)]
    [InlineData("A.MP4", true)]
    [InlineData("b.mov", true)]
    [InlineData("c.mkv", true)]
    [InlineData("d.avi", false)]
    [InlineData("e.srt", false)]
    [InlineData("noext", false)]
    public void Recognizes_supported_video_case_insensitively(string path, bool expected)
        => SupportedMedia.IsSupportedVideo(path).ShouldBe(expected);

    [Theory]
    [InlineData("kayit.wav", true)]
    [InlineData("KAYIT.WAV", true)]
    [InlineData("podcast.mp3", true)]
    [InlineData("ses.m4a", true)]
    [InlineData("ses.flac", true)]
    [InlineData("ses.ogg", true)]
    [InlineData("film.mp4", false)]
    [InlineData("notlar.txt", false)]
    public void Recognizes_audio_files(string path, bool expected)
        => SupportedMedia.IsSupportedAudio(path).ShouldBe(expected);

    [Theory]
    [InlineData("film.mp4")]
    [InlineData("kayit.wav")]
    [InlineData("podcast.MP3")]
    public void Video_and_audio_files_both_open_as_media(string path)
        => SupportedMedia.IsSupportedMedia(path).ShouldBeTrue();

    [Fact]
    public void Subtitle_files_are_not_media()
        => SupportedMedia.IsSupportedMedia("film.srt").ShouldBeFalse();
}
