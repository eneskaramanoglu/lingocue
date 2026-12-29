# 0007. What the app says lives in language files

- Status: accepted
- Date: 2026-12-29

## Context

LingoCue started with Turkish texts written straight into the views and the code. An English interface needs
every text in two languages, and a third language later must not mean touching the code again.

## Decision

- **.NET resource files, no package.** `Strings.resx` (App) and `CoreStrings.resx` (Core, used by all libraries)
  hold the Turkish texts; a translation is one more file next to them, `Strings.en.resx`. The build generates a
  class with one property per text (`Strings.Save`), so a missing or misspelled key is a compile error.
- Views use `{x:Static s:Strings.Save}`, code uses `Strings.Save` and `Strings.SavedAs.With(path)`.
  `With` is `string.Format` plus a choice of word by number: `{0} {0|line|lines}`.
- **The language is chosen at start-up** (`InterfaceCulture`, before the first text is read). Texts are read once by the
  views, so changing it restarts the app. Live switching would need a binding for every text, for something done once.
- "System" is Turkish on a Turkish computer and English on any other. Numbers and dates follow the same choice, so
  code formats for people with the current culture and for files with the invariant one.
- On macOS the app must list its languages in `Info.plist` (`CFBundleLocalizations`); otherwise macOS says "English"
  when the app asks for the computer's language.
- A whole sentence is one text. Pieces joined in code cannot be translated, because word order differs.

## What stays in the code

Turkish that is data: line-breaking rules, words that give a language away, prompts, sentences Whisper makes up.
It follows the language of the *subtitles*, never the language of the interface.

## Consequences

- `LanguageFileTests` fails when a view or the code contains a text of its own, or a language file has an unused one.
- Names the app writes into a project (track names, "Konuşmacı 1") are kept as they were written; labels are
  recognized in every language.
