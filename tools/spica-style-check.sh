#!/usr/bin/env bash
# Lightweight style guard: flags raw Color literals inside app Draw code.
# This is a pragmatic P3 checker until a Roslyn analyzer is added.
#
# Theme/token definition files are exempt: they are the single place where raw
# colors are supposed to live (they get compiled into ThemeTokens).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
# -F: fixed string. A BRE would treat '\(' as a group opener, so the pattern
# must not escape the parenthesis.
PATTERN='new Color('
FILES=$(find src -path '*/bin' -prune -o -path '*/obj' -prune -o -name '*.cs' -print \
  | grep -E '/(Spica\.Demo|Spica\.MusicPlayer)/' \
  | grep -vE '/[^/]*(Theme|Tokens|Palette)\.cs$' || true)
FOUND=0
for f in $FILES; do
  if grep -nF "$PATTERN" "$f" >/tmp/spica-style-hits 2>/dev/null; then
    echo "[style-check] raw Color literals in $f"
    cat /tmp/spica-style-hits
    FOUND=1
  fi
done
if [[ $FOUND -eq 1 ]]; then
  echo "[style-check] WARNING: app draw code should prefer Theme.Tokens / Theme.Looks"
  exit 1
fi
echo "[style-check] ok"
