# 0008. Unsaved work is kept in a recovery copy, not in the user's file

- Status: accepted
- Date: 2026-12-30

## Context

A crash, a power cut or a forced shutdown lost everything since the last save. For a project that was never saved
that includes a transcription somebody paid for.

## Options considered

- **Save the user's file automatically.** Familiar from cloud editors, but a wrong edit or an unwanted translation would
  overwrite a good file, and a project that has no file yet would still be lost.
- **A separate copy** that is offered after a crash and disappears when the work is saved or given up.

## Decision

- A copy, in `<app data>/recovery`, one folder for each open window. **The user's file changes only when they save.**
- It is written in the background from the JSON that undo takes anyway (`ProjectHistory.Current`), so editing pays nothing
  extra: every 5 seconds while there are changes, at once after a transcription, correction or translation. The recognition
  runs, the largest part, are a file of their own that is written only when a run was added.
- A window holds its folder's `lock` file open. The system lets go of it however the process ends, so an unlocked folder is
  exactly the work of a window that is gone. No process ids, no "clean exit" flags, and two windows do not disturb each other.
- At the next start the app asks: Kurtar, Sonra or Sil. It never opens the work by itself, because the work may be what
  made it crash, and the copy stays until the recovered project is saved.
- If the user's file was changed after the copy, the recovered project loses its path: saving asks for a new name.

## Consequences

- At most about 5 seconds of typing are lost when the process is killed; an error inside .NET writes the rest first.
- The copies hold subtitle text. They stay on the computer and are not part of the diagnostics package.
- Every change must go through `MarkDirty`, as undo already requires; code that adds the result of a long run also calls
  `KeepResult`.
- There is no history of older versions; this is not a backup.
