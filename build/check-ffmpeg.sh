#!/usr/bin/env bash
# Proves that a packaged FFmpeg works on its own, the way it will on the user's computer: burns a subtitle in
# and looks at the picture, and checks the encoders and filters LingoCue uses.
# Usage: check-ffmpeg.sh <folder with ffmpeg and ffprobe>     (Windows: in Git Bash)
set -euo pipefail

dir="$(cd "$1" && pwd)"
exe=""; [ -f "$dir/ffmpeg.exe" ] && exe=".exe"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cd "$work"

fail() { echo "FFmpeg check failed: $*" >&2; exit 1; }

# No help from the build machine: a bare PATH, and on a Mac Homebrew's folders cannot even be read.
run() {
  local tool="$dir/$1$exe"
  shift
  if [ "$(uname)" = "Darwin" ]; then
    env -i HOME="$work" PATH=/usr/bin:/bin sandbox-exec \
      -p '(version 1)(allow default)(deny file-read* (subpath "/opt/homebrew") (subpath "/usr/local/Cellar") (subpath "/usr/local/opt"))' \
      "$tool" "$@"
  else
    PATH=/usr/bin "$tool" "$@"
  fi
}

run ffmpeg -hide_banner -version > version.txt || fail "ffmpeg does not start"
run ffprobe -hide_banner -version > /dev/null || fail "ffprobe does not start"
[ -s "$dir/LICENSE" ] && [ -s "$dir/README.txt" ] || fail "LICENSE or README.txt is missing"

encoders="libx264 libx265 prores_ks qtrle aac flac pcm_s16le mov_text ass"
case "$(uname)" in
  Darwin) encoders="$encoders h264_videotoolbox hevc_videotoolbox" ;;
  *) encoders="$encoders h264_nvenc hevc_nvenc h264_qsv hevc_qsv h264_amf hevc_amf" ;;
esac
run ffmpeg -hide_banner -encoders > encoders.txt
for name in $encoders; do grep -qE "^ [A-Z.]+ +$name " encoders.txt || fail "encoder $name is missing"; done
run ffmpeg -hide_banner -filters > filters.txt
for name in ass scale format overlay; do grep -qE "^ [A-Z.|]+ +$name " filters.txt || fail "filter $name is missing"; done

cat > text.ass <<'ASS'
[Script Info]
ScriptType: v4.00+
PlayResX: 640
PlayResY: 360

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Default,Arial,60,&H00FFFFFF,&H00FFFFFF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,0,0,5,10,10,10,1

[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: 0,0:00:00.00,0:00:05.00,Default,,0,0,0,,Işık ğüşöç
ASS

# White text on black: the brightest pixel tells whether anything was drawn.
brightest() {
  run ffmpeg -v error -f lavfi -i "color=black:s=640x360:r=5:d=1" \
    -vf "$1format=yuv420p,signalstats,metadata=print:key=lavfi.signalstats.YMAX:file=stats.txt" -c:v libx264 -y "$2" 2> errors.txt ||
    { cat errors.txt >&2; fail "burning in did not run"; }
  sed -n 's/.*YMAX=\([0-9]*\).*/\1/p' stats.txt | sort -n | tail -1
}
[ "$(brightest '' plain.mp4)" -lt 50 ] || fail "the empty picture is not black"
[ "$(brightest 'ass=text.ass,' burned.mp4)" -gt 200 ] || fail "the subtitle was not drawn"
[ "$(run ffprobe -v error -show_entries stream=codec_name -of csv=p=0 burned.mp4 | tr -d '\r\n')" = "h264" ] || fail "ffprobe cannot read the result"

echo "FFmpeg check passed: $(head -1 version.txt | tr -d '\r' | cut -d' ' -f1-3), subtitle drawn, $(echo $encoders | wc -w | tr -d ' ') encoders"
