#!/usr/bin/env bash
# Puts Homebrew's ffmpeg-full (with libass, for burning subtitles in) into LingoCue.app.
# Usage: bundle-ffmpeg.sh <LingoCue.app>
#
# It gets a folder of its own, Contents/Resources/ffmpeg, with its own copies of the libraries: libmpv in
# Contents/Frameworks comes with Homebrew's plain ffmpeg, whose libavcodec has the same file name but other
# contents. Resources rather than Frameworks also keeps `codesign --deep` away, so the files are signed here.
set -euo pipefail

app="$1"
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$script_dir/bundle-common.sh"

dest="$app/Contents/Resources/ffmpeg"
brew_prefix="$(brew --prefix)"
prefix="$(brew --prefix ffmpeg-full)"
[ -x "$prefix/bin/ffmpeg" ] || { echo "ffmpeg-full not found (brew install ffmpeg-full)" >&2; exit 1; }

rm -rf "$dest"
mkdir -p "$dest/lib"
for tool in ffmpeg ffprobe; do
  cp -L "$prefix/bin/$tool" "$dest/$tool"
  chmod u+wx "$dest/$tool"
done

# @executable_path works for the tools and for the libraries that load each other: only these tools use them.
# No stdin: dylibbundler would otherwise wait for an answer when it cannot find a library.
dylibbundler -of -b \
  -x "$dest/ffmpeg" -x "$dest/ffprobe" \
  -d "$dest/lib/" -p "@executable_path/lib/" \
  -s "$prefix/lib" -s "$brew_prefix/lib" < /dev/null

files=("$dest/ffmpeg" "$dest/ffprobe" "$dest"/lib/*.dylib)
remove_duplicate_rpaths "${files[@]}"
require_no_homebrew "$brew_prefix" "${files[@]}"

# GPL v3: the license, and where the source of exactly these versions is.
license="$(find "$prefix/" -maxdepth 3 -name 'COPYING.GPLv3*' | head -1)"
[ -n "$license" ] || { echo "No GPL text in $prefix" >&2; exit 1; }
cp -L "$license" "$dest/LICENSE"
{
  echo "FFmpeg for LingoCue on macOS. License: GPL v3 (see LICENSE)."
  echo "Built by Homebrew, unmodified; only the library paths were changed so that it runs from the app."
  echo
  echo "Source code and build recipe: https://formulae.brew.sh/formula/ffmpeg-full"
  echo "The same page exists for every library below (https://formulae.brew.sh/formula/<name>)."
  echo
  brew list --versions ffmpeg-full
  brew deps --installed ffmpeg-full | xargs brew list --versions
  echo
  "$prefix/bin/ffmpeg" -hide_banner -version
} > "$dest/README.txt"

# arm64 runs only signed code, and changing the paths broke the signatures. Libraries first.
for file in "$dest"/lib/*.dylib "$dest/ffprobe" "$dest/ffmpeg"; do
  codesign --force --sign - "$file" 2>/dev/null
done

echo "Bundled FFmpeg with $(ls "$dest"/lib/*.dylib | wc -l | tr -d ' ') dylibs ($(du -sh "$dest" | cut -f1)), needs macOS $(newest_minos "${files[@]}")"
