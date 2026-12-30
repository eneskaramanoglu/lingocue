# CLAUDE.md — LingoCue

AI-assisted video subtitle editor (Windows + macOS). Avalonia UI on .NET 10.
Full plan: [docs/PLAN.md](docs/PLAN.md). Research and rationale: [docs/RESEARCH.md](docs/RESEARCH.md).
Architecture: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Decisions: [docs/adr/](docs/adr/).

The owner is an experienced C# backend developer, less experienced in UI: explain UI/XAML
choices briefly in PRs. Conversation language with the owner is Turkish; code, comments,
commit messages and identifiers are English. What the app says is in the language files, Turkish first (see Rules).

## Commands

```bash
dotnet build LingoCue.slnx                         # build everything
dotnet test --solution LingoCue.slnx               # run all tests (Microsoft.Testing.Platform runner)
dotnet run --project src/LingoCue.App              # run the app
dotnet publish src/LingoCue.App -c Release -r win-x64 --self-contained -o publish/win-x64
```

- SDK is pinned by `global.json` (10.0.x). `dotnet test` uses the new MTP mode, so pass
  `--solution` / `--project` (not a positional path).
- Logs: Windows `%APPDATA%\LingoCue\logs`, macOS `~/Library/Logs/LingoCue`.
- Run with a file: `dotnet run --project src/LingoCue.App -- video.mp4 [--subtitle preview.ass]`.
- **Native dependencies:** development uses an installed FFmpeg (`winget install Gyan.FFmpeg`, `brew install ffmpeg-full`:
  the plain Homebrew `ffmpeg` has no libass, so burn-in fails). Packages carry their own: Windows from
  `build/fetch-ffmpeg.ps1` at publish time, macOS from `build/macos/bundle-ffmpeg.sh`; `build/check-ffmpeg.sh <folder>`
  tests one. `LINGOCUE_FFMPEG_DIR=<folder>` makes the media tests use it (ADR 0006). libmpv: Windows builds download it automatically (`build/fetch-libmpv.ps1`,
  pinned + SHA256, output in `build/native/`, git-ignored); macOS dev needs `brew install mpv`.
- The website's pictures of the app: `dotnet run --file website/tools/make-screenshots.cs` (both languages, in memory, ~20 s), then
  `make-images.cs` for the social images. Retake them when the main window or the Stil tab changes. A merge to `main` publishes `website/`.
- Media integration tests generate clips with FFmpeg and skip without it; CI sets
  `LINGOCUE_REQUIRE_FFMPEG=1` so they fail instead.
- Opt-in real-engine tests (never in CI): `LINGOCUE_WHISPER_TEST_AUDIO=<turkish audio>` runs Whisper
  (downloads the ~1.1 GB model once to the app-data `models` folder);
  `LINGOCUE_GEMINI_TEST_AUDIO=<turkish audio>` plus a Gemini key (env `GEMINI_API_KEY` or the key saved
  in the app) calls the paid API (~$0.005/min). Both write a readable result to `%TEMP%`/`$TMPDIR`
  (`lingocue-whisper-test.txt`, `lingocue-gemini-test.txt`).
  `LINGOCUE_LLM_LIVE=1` plus a key lists the Gemini models (free, no generation call).
- LLM pipeline tests use `FakeChatClient` (tests/LingoCue.Llm.Tests); never spend on generation calls
  in tests. A real correction run on a short track costs well under a cent; ask the owner first.
- Test audio in Turkish can be synthesized on Windows with the OneCore "Tolga" voice (WinRT
  `Windows.Media.SpeechSynthesis`); never commit audio/video.

## Layout

| Project | Responsibility | May reference |
| --- | --- | --- |
| `LingoCue.Core` | Domain model, subtitle formats, segmentation, tr-TR text helpers, platform interfaces | nothing |
| `LingoCue.Media` | FFmpeg/ffprobe process wrappers | Core |
| `LingoCue.Transcription` | `ITranscriptionEngine`, Whisper.net, Gemini Transcribe | Core, Media |
| `LingoCue.Llm` | Correction + translation pipeline over `IChatClient` | Core |
| `LingoCue.Infrastructure` | OS-specific implementations (paths, keychain, settings) | Core |
| `LingoCue.App` | Avalonia UI (MVVM), composition root | all |

`tests/LingoCue.Core.Tests/Architecture/LayeringTests.cs` enforces that no library references Avalonia.

## Rules

- **Milestones:** plan first (steps + risks), wait for approval, then work on `feature/mX-...`.
- **Commits:** small, working steps, Conventional Commits (`feat:`, `fix:`, `test:`, `docs:`,
  `build:`, `ci:`, `chore:`, `refactor:`). `dotnet build` and `dotnet test` green before every commit.
- **Before every commit**, scan the staged diff for secrets:
  `git diff --cached | grep -nE "AIza[0-9A-Za-z_-]{20,}|sk-[A-Za-z0-9]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|xox[bp]-|-----BEGIN"`.
  Never commit keys, `.env`, real videos/audio or personal data. The repo is public.
- **Packages:** versions only in `Directory.Packages.props`. Check the package's current docs on
  NuGet/GitHub before using it; API shapes and model names in training data may be stale.
- **Warnings are errors.** Fix analyzers rather than suppressing; suppress only with a comment.
- **Platform code:** only `LingoCue.Infrastructure` may call `OperatingSystem.IsWindows()/IsMacOS()`;
  everything else goes through interfaces in `LingoCue.Core.Platform`. Use `Path.Combine`;
  macOS file systems may be case-sensitive.
- **Texts:** everything people read goes into `App/Resources/Strings.resx` (libraries: `Core/Resources/CoreStrings.resx`), never into
  XAML or code: `{x:Static s:Strings.Save}`, `Strings.SavedAs.With(path)`. Whole sentences, not pieces joined in code.
  `{0} {0|line|lines}` chooses a word by number (not in a `StringFormat`). `LanguageFileTests` enforces it (ADR 0007).
  The guides (`docs/KULLANIM.md`, `docs/USER-GUIDE.md`) say the same and name menus exactly as the app does (tested).
  Every text needs its English in `*.en.resx`. Tests run in Turkish (`tests/TurkishInterface.cs`). Numbers and dates for people:
  current culture, never `tr-TR`; `LanguageNames.Of` names a language in the app's language.
- **Turkish text:** casing via `TurkishText` / `CultureInfo("tr-TR")`, never invariant casing.
  Files are UTF-8 (SRT has an optional BOM).
- **Async:** long work never blocks the UI thread; take a `CancellationToken` and report `IProgress<T>`.
- **LLM/ASR:** timestamps come only from the ASR engine; never ask Gemini Flash/Pro for timing.
  Model names are never hard-coded; they come from the provider's model list and settings.
- **Tests:** xUnit v3 + Shouldly. Tests calling real APIs read keys from environment variables
  and are skipped when missing. Media tests generate sample media with FFmpeg at test time.
- **Video:** the UI talks to `IVideoPlayer` only (mpv implementation in `App/Playback`, ADR 0001).
  The mpv view renders through OpenGL on all platforms (ADR 0002); keep `Renderer="OpenGl"`.
- **Preview = output:** the preview ASS comes from `AssScriptBuilder` (Core); burn-in must use the
  same builder. Never render subtitles with Avalonia text for preview. Fonts: the preview uses
  `<project folder>/fonts` (mpv `sub-fonts-dir`); burn-in must pass the same folder as `fontsdir`.
- **Subtitle text model:** line breaks are `\n`; inline formatting is kept as written (HTML tags from
  SRT/VTT or ASS overrides) and converted by `TagConverter` when writing another format.
- **Turkish typing in UI tests:** this machine has Caps Lock on and a Turkish layout; `SendKeys`
  flips case and turns `i` into `İ`. Paste text via the clipboard instead of typing it.
- **MVVM:** CommunityToolkit.Mvvm with `[ObservableProperty] public partial ...` properties and
  `[RelayCommand]`. Views are resolved from DI; compiled bindings (`x:DataType`) everywhere.
  `Run.Text` (and other text inlines) bind two-way by default: always add `Mode=OneWay` for display
  text (`XamlRulesTests` enforces it for `Run`).
- **Numbers in the Stil panel** use `NumberSlider`, not `NumericUpDown`. Dragging anything there goes through
  `StyleEditorViewModel.BeginGesture/EndGesture`, so it stays one undo step.
- **Unsaved work:** every change goes through `MarkDirty` (undo and the recovery copy both hang on it); after the result of a
  long or paid run also call `KeepResult()`. Closing questions belong in `ConfirmCloseAsync` (ADR 0008).
- **Long jobs** run between `BeginJob` and `EndJob`; what a stopped one had finished is in the project before `EndJob`, so it is
  never paid for twice (ADR 0009). Runs in `Project.AsrRuns` and `UnfinishedRuns` are replaced, never changed in place.
- **Title bar and menu:** menu entries go into `AppMenu.Entries`, not into XAML (it also feeds the macOS menu bar). A
  control in the title bar needs `WindowDecorationProperties.ElementRole="User"`, or a click on it drags the window.
- **UI tests** (`tests/LingoCue.App.Tests`) run headless: wrap the body in `Headless.Run(...)`.
- **Milestone close:** update CHANGELOG, add the version's steps to `docs/TESTING-macos.md`, open a
  PR, merge only with the owner's approval, tag `vX.Y.Z` (release.yml publishes win-x64 + osx-arm64).
