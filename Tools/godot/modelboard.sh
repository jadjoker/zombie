#!/usr/bin/env bash
# The art review board's loops: runs --modelboard in a window (fixed 30 fps steps), then turns each loop's
# frames into an animated webp. Usage: bash Tools/godot/modelboard.sh <out dir> [--only a,b]
set -euo pipefail
OUT="${1:?out dir}"; shift || true
GODOT="${GODOT:-C:/Users/smitt/Projects/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
mkdir -p "$OUT/frames" "$OUT/loops"
[ "${SKIP_CAPTURE:-}" = 1 ] || { rm -f "$OUT/frames/manifest.tsv"; "$GODOT" --path "$ROOT/godot" --resolution 960x540 --fixed-fps 30 res://scenes/water_level.tscn -- --autotest --modelboard --shots "$(cygpath -w "$OUT/frames" 2>/dev/null || echo "$OUT/frames")" "$@"; }
while IFS=$'\t' read -r model anim label frames; do
  [ "$frames" -gt 1 ] || continue
  mkdir -p "$OUT/loops/$model"
  ffmpeg -hide_banner -loglevel error -y -framerate 15 -i "$OUT/frames/$model/$anim/%04d.jpg" \
    -vf "scale=400:-2:flags=lanczos" -c:v libwebp_anim -quality 50 -compression_level 5 -loop 0 "$OUT/loops/$model/$anim.webp"
done < "$OUT/frames/manifest.tsv"
cp "$OUT/frames/manifest.tsv" "$OUT/loops/"
du -sh "$OUT/loops"
