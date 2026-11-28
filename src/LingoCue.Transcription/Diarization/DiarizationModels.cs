using LingoCue.Transcription.Models;

namespace LingoCue.Transcription.Diarization;

/// <summary>The two small models local speaker separation needs, downloaded on first use.</summary>
public static class DiarizationModels
{
    /// <summary>pyannote segmentation 3.0 (MIT), exported to ONNX by sherpa-onnx: finds speaker changes and overlaps.</summary>
    public static ModelFile Segmentation { get; } = new(
        "pyannote-segmentation-3.0.onnx",
        new Uri("https://huggingface.co/csukuangfj/sherpa-onnx-pyannote-segmentation-3-0/resolve/main/model.onnx"),
        5_992_913,
        "220ad67ca923bef2fa91f2390c786097bf305bceb5e261d4af67b38e938e1079");

    /// <summary>
    /// 3D-Speaker CAM++ trained on VoxCeleb (Apache-2.0): a voice print per stretch of speech. On a
    /// four-person table recording it was as accurate as the larger models and the fastest.
    /// </summary>
    public static ModelFile Embedding { get; } = new(
        "3dspeaker-campplus-voxceleb-16k.onnx",
        new Uri("https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx"),
        29_596_979,
        "98daf9bcf1c8abf3db374fec4c27a5eda7c58705bb3f180d057b085a72a88bb5");

    public const int MinSpeakers = 2;

    public const int MaxSpeakers = 8;
}
