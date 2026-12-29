# Shared by bundle-libmpv.sh and bundle-ffmpeg.sh (source it).

rpaths() { otool -l "$1" | awk '/cmd LC_RPATH/ { getline; getline; print $2 }'; }

# dylibbundler can leave the same LC_RPATH twice; dyld refuses to load such a file.
remove_duplicate_rpaths() {
  local file duplicate
  for file in "$@"; do
    # -delete_rpath removes one copy per call, so repeat until no path is listed twice.
    while duplicate="$(rpaths "$file" | sort | uniq -d | sed -n 1p)" && [ -n "$duplicate" ]; do
      install_name_tool -delete_rpath "$duplicate" "$file" 2>/dev/null
    done
  done
}

# Nothing may point back to the build machine's Homebrew: the user does not have it.
require_no_homebrew() {
  local prefix="$1" leftover=0 file
  shift
  for file in "$@"; do
    if otool -L "$file" | tail -n +2 | grep -E "$prefix|/usr/local/(opt|Cellar)"; then
      echo "Unbundled Homebrew reference in $file" >&2
      leftover=1
    fi
  done
  [ "$leftover" -eq 0 ]
}

# The newest macOS version any of the files was built for: the app cannot start on an older one.
newest_minos() {
  local file
  for file in "$@"; do vtool -show-build "$file" 2>/dev/null | awk '/minos/ { print $2 }' || true; done | sort -V | tail -1
}

# The app must not promise an older macOS than its files were built for: there it could quit without a word,
# while macOS explains a too high LSMinimumSystemVersion to the user. Homebrew's files follow the system of the
# build machine, so a newer runner image raises this. A higher minor version is only reported: such a file
# normally still loads.
require_minimum_macos() {
  local app="$1" stated file built newest="0"
  stated="$(sed -n '/LSMinimumSystemVersion/{n;s/.*<string>\(.*\)<\/string>.*/\1/p;}' "$app/Contents/Info.plist")"
  [ -n "$stated" ] || { echo "No LSMinimumSystemVersion in Info.plist" >&2; return 1; }
  while IFS= read -r -d '' file; do
    built="$(newest_minos "$file")"
    [ -n "$built" ] || continue
    if [ "$(printf '%s\n%s\n' "$stated" "$built" | sort -V | tail -1)" != "$stated" ]; then
      echo "Built for macOS $built, the app says $stated: ${file#"$app"/}"
    fi
    newest="$(printf '%s\n%s\n' "$newest" "$built" | sort -V | tail -1)"
  done < <(find "$app/Contents" \( -name '*.dylib' -o -name ffmpeg -o -name ffprobe -o -name LingoCue \) -type f -print0)
  if [ "${newest%%.*}" -gt "${stated%%.*}" ]; then
    echo "The app needs macOS $newest but Info.plist says $stated: raise it there, in README, both guides (docs/KULLANIM.md, docs/USER-GUIDE.md) and the website" >&2
    return 1
  fi
  echo "Minimum macOS $stated is right (newest file: $newest)"
}
