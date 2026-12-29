#!/usr/bin/env bash
# Copies Homebrew's libmpv and all of its non-system dependencies into LingoCue.app/Contents/Frameworks
# and rewrites their load paths to @loader_path, so the app runs on Macs without Homebrew.
# Requires: brew install mpv dylibbundler
# Usage: bundle-libmpv.sh <path/to/LingoCue.app>
set -euo pipefail

source "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/bundle-common.sh"

app="$1"
frameworks="$app/Contents/Frameworks"
brew_prefix="$(brew --prefix)"
libmpv="$(brew --prefix mpv)/lib/libmpv.2.dylib"

if [ ! -f "$libmpv" ]; then
  echo "libmpv not found at $libmpv (brew install mpv)" >&2
  exit 1
fi

mkdir -p "$frameworks"
cp -L "$libmpv" "$frameworks/libmpv.2.dylib"
chmod u+w "$frameworks/libmpv.2.dylib"
install_name_tool -id "@loader_path/libmpv.2.dylib" "$frameworks/libmpv.2.dylib"

# -of overwrite, -b bundle deps, -x fix this file, -d destination, -p install path prefix, -s search path.
dylibbundler -of -b \
  -x "$frameworks/libmpv.2.dylib" \
  -d "$frameworks/" \
  -p "@loader_path/" \
  -s "$brew_prefix/lib"

# dylibbundler adds an LC_RPATH for -p even when the file already has one, and Homebrew's libmpv
# already carries @loader_path/. dyld (macOS 15) refuses to load a file with a duplicate LC_RPATH,
# so keep one copy of each rpath.
remove_duplicate_rpaths "$frameworks"/*.dylib

# Fail loudly if anything still points into Homebrew.
require_no_homebrew "$brew_prefix" "$frameworks"/*.dylib

count=$(ls "$frameworks"/*.dylib | wc -l | tr -d ' ')
size=$(du -sh "$frameworks" | cut -f1)
echo "Bundled libmpv with $count dylibs ($size) into $frameworks, needs macOS $(newest_minos "$frameworks"/*.dylib)"
