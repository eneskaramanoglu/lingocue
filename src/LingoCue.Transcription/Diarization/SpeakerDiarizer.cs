using SherpaOnnx;

namespace LingoCue.Transcription.Diarization;

/// <summary>One stretch of speech by one speaker (0-based, in order of the clustering).</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

/// <summary>
/// Local speaker separation with sherpa-onnx (pyannote segmentation + CAM++ voice prints), on the same
/// 16 kHz audio Whisper hears. It runs on the CPU, so it can work while Whisper decodes on the GPU.
/// The number of speakers has to be given: with a similarity threshold instead, the same four-person
/// recording came out as 1 or as 60 speakers.
/// </summary>
public static class SpeakerDiarizer
{
    public static Task<IReadOnlyList<SpeakerTurn>> RunAsync(
        string segmentationModel, string embeddingModel, float[] samples, int speakers,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThan(speakers, 1);
        return Task.Run(() => Run(segmentationModel, embeddingModel, samples, speakers, progress, cancellationToken), cancellationToken);
    }

    private static IReadOnlyList<SpeakerTurn> Run(
        string segmentationModel, string embeddingModel, float[] samples, int speakers, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        // Leave the other half of the cores to FFmpeg, the UI and Whisper's own CPU work.
        var threads = Math.Max(1, Environment.ProcessorCount / 2);
        var config = new OfflineSpeakerDiarizationConfig();
        config.Segmentation.Pyannote.Model = segmentationModel;
        config.Segmentation.NumThreads = threads;
        config.Embedding.Model = embeddingModel;
        config.Embedding.NumThreads = threads;
        config.Clustering.NumClusters = speakers;
        config.MinDurationOn = 0.2f;
        config.MinDurationOff = 0.3f;

        using var diarization = new OfflineSpeakerDiarization(config);
        if (diarization.SampleRate != 16000)
        {
            throw new InvalidOperationException($"The speaker models expect {diarization.SampleRate} Hz audio.");
        }

        // sherpa-onnx stops when the callback returns non-zero.
        var callback = new OfflineSpeakerDiarizationProgressCallback((done, total, _) =>
        {
            progress?.Report(total > 0 ? (double)done / total : 0);
            return cancellationToken.IsCancellationRequested ? 1 : 0;
        });
        var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        cancellationToken.ThrowIfCancellationRequested();
        return [.. segments.Select(s => new SpeakerTurn(TimeSpan.FromSeconds(s.Start), TimeSpan.FromSeconds(s.End), s.Speaker)).OrderBy(t => t.Start)];
    }
}
