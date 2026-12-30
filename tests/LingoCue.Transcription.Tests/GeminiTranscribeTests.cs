using System.Net;
using System.Text;
using System.Text.Json;
using LingoCue.Media.Audio;
using LingoCue.Transcription.Gemini;
using Microsoft.Extensions.Logging.Abstractions;

namespace LingoCue.Transcription.Tests;

public sealed class GeminiTranscribeTests : IDisposable
{
    private readonly string _audio = Path.Combine(Path.GetTempPath(), $"lingocue-gemini-{Guid.NewGuid():N}.flac");

    public GeminiTranscribeTests() => File.WriteAllBytes(_audio, [1, 2, 3, 4]);

    public void Dispose() => File.Delete(_audio);

    private const string StepsResponse = """
        {
          "id": "interactions/abc123xyz",
          "status": "completed",
          "steps": [ { "id": "step_001", "type": "model_output", "content": [ {
            "type": "text", "text": "Merhaba dünya",
            "annotations": [
              { "type": "word_info", "text": "Merhaba", "speaker": "spk_1", "start_offset": "0.100s", "end_offset": "0.400s" },
              { "type": "word_info", "text": "dünya", "speaker": "spk_2", "start_offset": "0.500s", "end_offset": "0.800s" }
            ] } ] } ]
        }
        """;

    private const string OutputsResponse = """
        { "status": "completed", "outputs": [ { "type": "text", "text": "Evet",
          "annotations": [ { "type": "word_info", "text": "Evet", "startOffset": "1.5s", "endOffset": "2s" } ] } ] }
        """;

    private static (GeminiTranscribeClient Client, FakeGemini Server) Create(params HttpResponseMessage[] interactionResponses)
    {
        var server = new FakeGemini(interactionResponses);
        var client = new GeminiTranscribeClient(new HttpClient(server), NullLogger<GeminiTranscribeClient>.Instance)
        {
            Delay = (_, _) => Task.CompletedTask,
        };
        return (client, server);
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Uploads_then_requests_verbatim_word_timestamps_in_turkish()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, server) = Create(Json(StepsResponse));

        var file = await client.UploadAsync("KEY", _audio, "audio/flac", ct);
        var words = await client.TranscribeAsync("KEY", GeminiTranscribeEngine.ModelId, file, ["tr-TR"], diarize: true, ct);

        file.Uri.ShouldBe("https://files.test/abc");
        server.UploadCommand.ShouldBe("upload, finalize");
        server.AllRequestsHadKey.ShouldBeTrue();

        using var body = JsonDocument.Parse(server.InteractionBody!);
        var root = body.RootElement;
        root.GetProperty("model").GetString().ShouldBe("models/gemini-3.5-transcribe");
        root.GetProperty("input")[0].GetProperty("uri").GetString().ShouldBe("https://files.test/abc");
        var config = root.GetProperty("generation_config").GetProperty("transcription_config");
        config.GetProperty("language_codes")[0].GetString().ShouldBe("tr-TR");
        var mode = config.GetProperty("mode");
        mode.GetProperty("type").GetString().ShouldBe("verbatim");
        mode.GetProperty("timestamp_granularities")[0].GetString().ShouldBe("word");
        mode.GetProperty("diarization_mode").GetString().ShouldBe("speaker");

        words.Count.ShouldBe(2);
        words[0].Text.ShouldBe("Merhaba");
        words[0].Start.ShouldBe(TimeSpan.FromMilliseconds(100));
        words[1].End.ShouldBe(TimeSpan.FromMilliseconds(800));
        words[1].Speaker.ShouldBe("spk_2");
    }

    [Fact]
    public async Task Reads_the_alternative_outputs_shape()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = Create(Json(OutputsResponse));
        var file = await client.UploadAsync("KEY", _audio, "audio/flac", ct);

        var word = (await client.TranscribeAsync("KEY", "gemini-3.5-transcribe", file, null, false, ct)).ShouldHaveSingleItem();

        word.Start.ShouldBe(TimeSpan.FromSeconds(1.5));
        word.End.ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Polls_a_running_interaction_and_retries_rate_limits()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, server) = Create(
            Json("""{ "error": { "message": "quota" } }""", HttpStatusCode.TooManyRequests),
            Json("""{ "id": "interactions/x1", "status": "in_progress" }"""),
            Json(StepsResponse));
        var file = await client.UploadAsync("KEY", _audio, "audio/flac", ct);

        var words = await client.TranscribeAsync("KEY", "gemini-3.5-transcribe", file, null, false, ct);

        words.Count.ShouldBe(2);
        server.InteractionCalls.ShouldBe(3);
        server.LastInteractionPath.ShouldBe("/v1beta/interactions/x1");
    }

    [Fact]
    public async Task Invalid_key_gives_a_turkish_remedy()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = Create(Json("""{ "error": { "message": "API key not valid" } }""", HttpStatusCode.Forbidden));
        var file = await client.UploadAsync("KEY", _audio, "audio/flac", ct);

        var ex = await Should.ThrowAsync<TranscriptionException>(() => client.TranscribeAsync("KEY", "m", file, null, false, ct));

        ex.Message.ShouldContain("403");
        ex.Remedy!.ShouldContain("anahtar");
    }

    [Theory]
    [InlineData("tr", "tr-TR")]
    [InlineData("tr-TR", "tr-TR")]
    [InlineData("en", "en-US")]
    public void Maps_languages_to_bcp47_with_region(string input, string expected)
        => GeminiTranscribeEngine.ToGeminiLanguages(input)!.ShouldBe([expected]);

    [Fact]
    public void Auto_language_is_omitted_and_cost_is_estimated()
    {
        GeminiTranscribeEngine.ToGeminiLanguages(null).ShouldBeNull();
        GeminiTranscribeEngine.ToGeminiLanguages("auto").ShouldBeNull();
        GeminiTranscribeEngine.EstimateCost(TimeSpan.FromMinutes(10)).ShouldBe(0.05m);
    }

    private sealed class FakeGemini(HttpResponseMessage[] interactionResponses) : HttpMessageHandler
    {
        private int _next;

        public string? UploadCommand { get; private set; }

        public string? InteractionBody { get; private set; }

        public int InteractionCalls { get; private set; }

        public string? LastInteractionPath { get; private set; }

        public bool AllRequestsHadKey { get; private set; } = true;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/upload/v1beta/files")
            {
                AllRequestsHadKey &= request.Headers.TryGetValues("x-goog-api-key", out var k) && k.Single() == "KEY";
                var start = new HttpResponseMessage(HttpStatusCode.OK);
                start.Headers.Add("x-goog-upload-url", "https://upload.test/session/1");
                return start;
            }

            if (request.RequestUri.Host == "upload.test")
            {
                UploadCommand = request.Headers.GetValues("X-Goog-Upload-Command").Single();
                return Json("""{ "file": { "name": "files/abc", "uri": "https://files.test/abc", "mimeType": "audio/flac" } }""");
            }

            AllRequestsHadKey &= request.Headers.TryGetValues("x-goog-api-key", out var key) && key.Single() == "KEY";
            if (request.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.OK); // the uploaded audio
            }

            InteractionCalls++;
            LastInteractionPath = path;
            if (request.Method == HttpMethod.Post)
            {
                InteractionBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            }

            return interactionResponses[Math.Min(_next++, interactionResponses.Length - 1)];
        }
    }

    private static string WordAt(string text) => $$"""
        { "status": "completed", "outputs": [ { "type": "text", "text": "{{text}}",
          "annotations": [ { "type": "word_info", "text": "{{text}}", "startOffset": "1.5s", "endOffset": "2s" } ] } ] }
        """;

    private static GeminiTranscribeEngine Engine(GeminiTranscribeClient client, SilentAudio audio)
        => new(audio, client, () => "KEY", NullLogger<GeminiTranscribeEngine>.Instance);

    [Fact]
    public async Task A_long_recording_that_fails_goes_on_with_the_missing_parts_only()
    {
        var ct = TestContext.Current.CancellationToken;
        var audio = new SilentAudio();
        var parts = new Parts();
        var request = new TranscriptionRequest("film.mp4", TimeSpan.FromMinutes(70), "tr", GeminiTranscribeEngine.ModelId, OnPart: parts);
        var (client, server) = Create(Json(WordAt("bir")), Json(WordAt("iki")), Json("""{ "error": { "message": "API key not valid" } }""", HttpStatusCode.Forbidden));

        await Should.ThrowAsync<TranscriptionException>(() => Engine(client, audio).TranscribeAsync(request, cancellationToken: ct));

        parts.Select(p => (p.Parts, p.Until, p.Words.Count, p.CostUsd)).ShouldBe(
            [(1, TimeSpan.FromMinutes(24), 1, 0.12m), (2, TimeSpan.FromMinutes(49), 2, 0.245m)]);

        var progress = new List<TranscriptionProgress>();
        audio.Extracted.Clear();
        parts.Clear();
        (client, server) = Create(Json(WordAt("üç")));
        var result = await Engine(client, audio).TranscribeAsync(request with { Beginning = Beginning() }, new Collect(progress), ct);

        audio.Extracted.ShouldBe([(TimeSpan.FromMinutes(49), TimeSpan.FromMinutes(21))]);
        server.InteractionCalls.ShouldBe(1);
        parts.ShouldBeEmpty(); // the last part is the result
        result.Words.Select(w => (w.Text, w.Start)).ShouldBe([
            ("bir", TimeSpan.FromSeconds(1.5)),
            ("iki", TimeSpan.FromMinutes(24) + TimeSpan.FromSeconds(1.5)),
            ("üç", TimeSpan.FromMinutes(49) + TimeSpan.FromSeconds(1.5)),
        ]);
        result.EstimatedCostUsd.ShouldBe(0.105m);
        progress.Where(p => p.Detail is not null).ShouldAllBe(p => p.Detail == "Parça 3/3" && p.Fraction > 0.66);

        RecognizedPart Beginning() => new(TimeSpan.FromMinutes(49), 2,
        [
            new("bir", TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2)),
            new("iki", TimeSpan.FromMinutes(24) + TimeSpan.FromSeconds(1.5), TimeSpan.FromMinutes(24) + TimeSpan.FromSeconds(2)),
        ], TimeSpan.FromMinutes(3), 0.245m);
    }

    /// <summary>Reports at once, on the thread of the engine.</summary>
    private sealed class Parts : List<RecognizedPart>, IProgress<RecognizedPart>
    {
        public void Report(RecognizedPart value) => Add(value);
    }

    private sealed class Collect(List<TranscriptionProgress> into) : IProgress<TranscriptionProgress>
    {
        public void Report(TranscriptionProgress value) => into.Add(value);
    }

    /// <summary>Audio with one pause, at minute 24, and files with nothing in them.</summary>
    private sealed class SilentAudio : IAudioExtractor
    {
        public List<(TimeSpan Start, TimeSpan Duration)> Extracted { get; } = [];

        public Task ExtractAsync(string inputPath, string outputPath, AudioOutputFormat format, TimeSpan? start = null, TimeSpan? duration = null,
            TimeSpan? totalForProgress = null, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            Extracted.Add((start!.Value, duration!.Value));
            return File.WriteAllBytesAsync(outputPath, [1, 2, 3], cancellationToken);
        }

        public Task<IReadOnlyList<SilenceInterval>> DetectSilenceAsync(string inputPath, TimeSpan total, double noiseDb = -35, TimeSpan? minSilence = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<SilenceInterval>>([new(TimeSpan.FromMinutes(23.9), TimeSpan.FromMinutes(24.1))]);
    }
}
