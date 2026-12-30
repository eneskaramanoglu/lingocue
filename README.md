# LingoCue

[![CI](https://github.com/eneskaramanoglu/lingocue/actions/workflows/ci.yml/badge.svg)](https://github.com/eneskaramanoglu/lingocue/actions/workflows/ci.yml)

AI-assisted subtitle editor for Windows and macOS (Apple Silicon), in English and Turkish.

![The LingoCue editor: the video with its subtitles and a timeline on the left, the subtitle lines on the right](website/assets/img/en/editor.webp)

Drop in a video or an audio file and get:
- word-timed speech recognition (local Whisper or Gemini Transcribe),
- readable subtitle lines and an AI correction pass (Gemini or a local model through Ollama),
- translation into several languages at once (English, Spanish, Korean, Turkish and more),
- a live styled preview with background boxes, karaoke and bilingual layout,
- export to SRT / VTT / ASS, or a burned-in or soft-subbed video.

**User guide:** [English](docs/USER-GUIDE.md) · [Türkçe](docs/KULLANIM.md) · **Website:** [lingocue.vercel.app](https://lingocue.vercel.app/en)

## Download

Get the latest version from [Releases](https://github.com/eneskaramanoglu/lingocue/releases/latest).

- **Windows (x64):** `LingoCue-win-Setup.exe`. It installs per user, with no admin rights, and updates
  itself. Windows SmartScreen may warn because the app is not code-signed: **More info → Run anyway**.
  `LingoCue-win-Portable.zip` runs without installing.
- **macOS 15 or newer (Apple Silicon):** `LingoCue-<version>-osx-arm64.dmg`. Drag LingoCue to Applications.

### macOS: the app is not notarized

The macOS build is not signed with an Apple Developer ID, so Gatekeeper reports it as damaged
or blocks it. Remove the quarantine flag once after copying it to Applications:

```bash
xattr -dr com.apple.quarantine /Applications/LingoCue.app
```

The app tells you when a new version is out; install the new `.dmg` the same way.

### Nothing else to install

The packages contain FFmpeg (audio, video, burning subtitles in) and libmpv (the preview). An FFmpeg you installed
yourself is not touched and not used.

## Updates and privacy

- **Update check.** At start-up, at most once a day, the app asks GitHub for the latest version number.
  You can turn this off in Preferences → General.
- **Videos.** They stay on your computer with local Whisper and Ollama.
- **Cloud engines.** Gemini receives the audio (Gemini Transcribe) or the subtitle text (correction and
  translation).
- **API keys.** They are stored in Windows Credential Manager or the macOS Keychain, never in files.
- **Bug reports.** Help → Create a diagnostics package saves a zip that you can attach to a bug report;
  nothing is sent automatically.

## Build from source

Requirements:

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- FFmpeg: `winget install Gyan.FFmpeg` (Windows) or `brew install ffmpeg-full` (macOS). The plain
  `ffmpeg` formula lacks libass, which burning in subtitles needs.
- libmpv: downloaded automatically on Windows builds; on macOS `brew install mpv`.

```bash
dotnet build LingoCue.slnx
dotnet test --solution LingoCue.slnx
dotnet run --project src/LingoCue.App
```

Packaging: `.github/workflows/release.yml` builds both platforms on a `v*` tag. Windows uses
Velopack (`build/windows/pack.ps1`); macOS uses `build/macos/make-app.sh` and `build/macos/make-dmg.sh`.
`build/appicon/make-icon.cs` regenerates the icons.

## Tech stack

- .NET 10 · Avalonia UI · CommunityToolkit.Mvvm · Microsoft.Extensions · Serilog
- libmpv (HanumanInstitute.LibMpv) · FFmpeg/ffprobe · libass
- Whisper.net (whisper.cpp; CUDA, Vulkan, Metal) · Gemini (Google Gen AI SDK, Microsoft.Extensions.AI) · Ollama
- Velopack · xUnit v3 + Shouldly

## Documentation

- [Website](website/) (static, deployed with Vercel; `website/tools/make-screenshots.cs` takes its
  pictures of the app, `make-images.cs` rebuilds its icons and social images from them)
- User guide: [English](docs/USER-GUIDE.md), [Turkish](docs/KULLANIM.md)
- [Plan and roadmap](docs/PLAN.md) (Turkish)
- [Architecture](docs/ARCHITECTURE.md)
- [Research notes](docs/RESEARCH.md) (Turkish)
- [macOS manual test checklist](docs/TESTING-macos.md)
- [Architecture decision records](docs/adr/)

## License

LingoCue is [MIT](LICENSE) licensed. The packages also contain two programs under the GPL,
which keep their own license:

- **FFmpeg** (GPL v3), run as a separate program. Its license and the exact source versions are next to it, in
  `ffmpeg\README.txt` on Windows and `LingoCue.app/Contents/Resources/ffmpeg/README.txt` on a Mac.
- **libmpv** (GPL-2.0-or-later); its source is at [mpv.io](https://mpv.io).

Help → About LingoCue lists every component and its license.
