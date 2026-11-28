# 0005. Local speaker separation: sherpa-onnx, a given speaker count, one speaker per phrase

- Status: accepted
- Date: 2026-11-28

## Context

The owner records table talks with a camera: four people, one microphone. Whisper writes one stream of text
with no speakers, so lines mix people and the editor cannot tell who said what. Gemini Transcribe separates
speakers, but it is paid and sends the recording to the cloud. The data model already had a speaker per
word and per cue, and the segmenter already breaks lines when the speaker changes.

## Options considered

1. **pyannote.audio (Python).** The reference, but it needs a Python runtime and PyTorch in the app.
2. **sherpa-onnx (`org.k2fsa.sherpa.onnx`, Apache-2.0).** The same pyannote segmentation 3.0 model exported to
   ONNX, plus a speaker-embedding model and clustering, behind a .NET API; native packages for win-x64 and
   osx-arm64. About 22 MB of native code (onnxruntime) per platform.
3. **Our own clustering on Whisper segments.** Whisper segments are too coarse at speaker changes, and we
   would still need an embedding model.

Measured with option 2 (CPU, half of the cores):

- Embedding models on a synthetic four-voice conversation (Windows TTS voices, known turns): 3D-Speaker
  CAM++ VoxCeleb, WeSpeaker ResNet34, 3D-Speaker ERes2Net and the zh/en CAM++ gave nearly the same result.
  Errors were the same everywhere: replies under a second ("Yes.", "네.") and two similar female voices.
- Speed: 20 s for a 5-minute recording, about 2 minutes for 31 minutes. It runs while Whisper decodes on the GPU.
- Speaker count: with a similarity threshold instead of a count, the same real recording came out as
  1 speaker (WeSpeaker, threshold ≥ 0.5) or 29–60 speakers (CAM++). With the count given, 4.

## Decision

Option 2 with CAM++ VoxCeleb (30 MB, the fastest) and pyannote segmentation 3.0 (6 MB, MIT). Both are
downloaded on first use and checked by SHA-256, like the Whisper models.

- **The user gives the number of speakers** (2–8). There is no automatic mode: it was not reliable.
- **One speaker per phrase.** Words are grouped into phrases (a sentence end or a pause of 0.5 s) and each
  phrase takes the speaker whose turns cover most of it. Per word, turn edges cut sentences in two
  ("Ben ne yemek | isterdim biliyor musun?").
- **Overlaps are reported, not solved.** Where two speakers' turns overlap for 0.2 s or more, the stretch is
  stored with the recognition run; lines sharing 0.3 s or more with it are marked for review, since Whisper
  writes one voice there.
- Speakers are labelled "Konuşmacı 1…8" in the order they are first heard; the editor renames them all at
  once (one undo step). Showing names in the subtitles ("Enes: …", only when the speaker changes) is a style
  option, off by default, applied by the same builder for preview, burn-in and SRT/VTT.

## Consequences

- The app grows by about 22 MB (onnxruntime and sherpa-onnx); the models are not bundled.
- A cached recognition run is reused only for the same speaker count.
- Short replies inside another speaker's phrase keep that speaker. Sending only the overlapping stretches
  to Gemini for a second look is a possible follow-up.
