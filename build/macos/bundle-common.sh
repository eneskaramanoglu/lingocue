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
  for file in "$@"; do vtool -show-build "$file" 2>/dev/null | awk '/minos/ { print $2 }'; done | sort -V | tail -1
}
