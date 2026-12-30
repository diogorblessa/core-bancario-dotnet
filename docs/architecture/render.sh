#!/usr/bin/env bash
# Gera de novo os PNG desta pasta, em 2x. Precisa de Python 3, do Chrome e de internet (fontes do banner); no Windows, rode no Git Bash.
set -euo pipefail
cd "$(dirname "$0")"
CHROME="${CHROME:-/c/Program Files/Google/Chrome/Application/chrome.exe}"
native() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
python3 draw.py "$(native "$out")"
for svg in "$out"/*.svg; do
  name=$(basename "$svg" .svg)
  size=$(sed -nE 's/^<svg [^>]*viewBox="0 0 ([0-9]+) ([0-9]+)".*/\1,\2/p' "$svg" | head -1)
  "$CHROME" --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=2 --virtual-time-budget=10000 --window-size="$size" \
    --user-data-dir="$(native "$out/profile")" --screenshot="$(native "$PWD/$name.png")" "file:///$(native "$svg")" 2>/dev/null
done
echo "Pronto. Abra cada PNG e confira."
