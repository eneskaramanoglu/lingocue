# 0009. Paid work that stops halfway keeps what was finished

- Status: accepted
- Date: 2026-12-30

## Context

A Gemini transcription of a long recording goes out in parts of at most 25 minutes, a correction or translation in batches of
30 lines. When one of them failed or the user canceled, everything before it was thrown away, although it had been paid for.

## Options considered

- **Store partial transcriptions as ordinary `AsrRun`s.** The cache would find them without new code, but an older LingoCue
  that opens the project would take half a recording for the whole.
- **A list of their own** in the project, which older versions ignore.
- For lines: **a new kind of partial track**, or the marks that lines without an answer already have.

## Decision

- **Transcription:** each finished part goes into `Project.UnfinishedRuns` and into the recovery copy at once, while the next
  part is running. The Transkribe window offers to go on; the same engine, model, language and speaker choice are needed, and
  a media file with the same length and size. Only the rest is sent, and the finished run has the words, time and price of
  both. Like `AsrRuns`, these are outside undo.
- **Correction and translation:** a run that stops returns its finished lines. The others get the `LlmFailed` mark, so the
  existing "Başarısız satırları yeniden dene" finishes them. One undo removes the track.
- Finishing the lines uses the engine, model and review the run was started with, not the ones in the preferences, unless
  those were changed since.
- Closing the app cancels the job, waits up to 5 seconds for it to hand over its lines, and then asks about unsaved work.

## Consequences

- The part that was on its way when the run stopped is lost and paid for again: up to 25 minutes of audio, or two batches.
- Batches are not written to the recovery copy while a correction runs. A crash in the middle of one loses those lines, which
  cost a fraction of a cent; a cancel or an error does not.
- Local engines do not work in parts. Whisper starts again from the beginning, for free.
- Which engine made a track is remembered only until the app is closed. After that the preferences decide.
- An unfinished run stays in the project until a run with the same settings gets to the end, and makes the file larger by its
  words.
