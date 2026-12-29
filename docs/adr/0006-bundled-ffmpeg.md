# 0006. FFmpeg ships with the app, as a separate GPL program

- Status: accepted
- Date: 2026-12-29

## Context

Until 1.6 the user had to install FFmpeg with winget or Homebrew before LingoCue could open a video. That is the largest
hurdle for someone who is not a developer, and it made results depend on whichever version was installed: Homebrew's
plain `ffmpeg`, for example, cannot burn subtitles in. The owner decided on the same day that LingoCue stays open
source for now, so GPL builds can be shipped.

## Options considered

1. **Download FFmpeg on first start.** Smaller installer, but the first start needs the internet and a third-party server.
2. **gyan.dev "full, shared" on Windows.** 235 MB installed; two programs share the libraries.
3. **gyan.dev "essentials", static, on Windows.** 211 MB installed for `ffmpeg.exe` and `ffprobe.exe`. It has every encoder and
   filter LingoCue uses, and all 115 media tests pass with it.
4. **LGPL builds.** Needed for a closed-source app. They have no x264 and x265, so software H.264 export would be lost.

## Decision

- **Windows:** option 3, pinned by version and SHA256 in `build/fetch-ffmpeg.ps1`, fetched when publishing. Development builds
  do not carry it.
- **macOS:** Homebrew's `ffmpeg-full` in `Contents/Resources/ffmpeg`, with its own copies of its libraries. libmpv in
  `Contents/Frameworks` comes with the plain `ffmpeg`, whose libraries have the same names and other contents.
- **The bundled one always wins** over an installed one.
- **It stays a separate program** that LingoCue starts. Its license and a README with the exact source versions lie beside it.
- **The release build proves it works:** the media tests run with the FFmpeg that is packaged, and `build/check-ffmpeg.sh` burns
  a subtitle in with the packaged copy, on a Mac without access to Homebrew's folders.

## Consequences

- The packages get larger; updates on Windows stay small, because an unchanged FFmpeg is not in the delta.
- LingoCue has to follow FFmpeg's security releases: change the version and the hash, run the media tests, release.
- The macOS version is whatever Homebrew has on the day of the release; the README beside it records it.
- Signing and notarizing the Mac app later has to include the files in `Contents/Resources/ffmpeg`.
- If LingoCue ever becomes closed source, FFmpeg and libmpv have to be replaced by LGPL builds first.
