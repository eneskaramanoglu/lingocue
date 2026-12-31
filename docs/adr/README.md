# Architecture Decision Records

One file per decision: `NNNN-short-title.md`, never edited after acceptance (supersede instead).

Template:

```markdown
# NNNN. Title

- Status: proposed | accepted | superseded by NNNN
- Date: YYYY-MM-DD

## Context
## Options considered
## Decision
## Consequences
```

| ADR | Title | Status |
| --- | --- | --- |
| [0001](0001-video-player.md) | Video player: libmpv via HanumanInstitute.LibMpv | accepted |
| [0002](0002-opengl-video-view-on-windows.md) | OpenGL video view on Windows too | accepted |
| [0003](0003-mixed-language-recognition.md) | Mixed-language recognition: per-region detection, one pass per language | accepted |
| [0004](0004-premiere-overlay-and-master-formats.md) | Subtitles for Premiere Pro: transparent overlay, master burn-in formats | accepted |
| [0005](0005-local-speaker-separation.md) | Local speaker separation: sherpa-onnx, a given speaker count, one speaker per phrase | accepted |
| [0006](0006-bundled-ffmpeg.md) | FFmpeg ships with the app, as a separate GPL program | accepted |
| [0007](0007-language-files.md) | What the app says lives in language files | accepted |
| [0008](0008-recovery-copies.md) | Unsaved work is kept in a recovery copy, not in the user's file | accepted |
| [0009](0009-unfinished-runs.md) | Paid work that stops halfway keeps what was finished | accepted |
