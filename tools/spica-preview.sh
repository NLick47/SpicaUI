#!/usr/bin/env bash
# Spica headless preview loop.
# Watches source files and rebuilds + renders an offscreen screenshot on change.
#
# Usage:
#   tools/spica-preview.sh src/Spica.MusicPlayer /tmp/spica-preview.bmp
#
# The app must support the standard Spica headless switches:
#   SPICA_HEADLESS=1 SPICA_SHOT=<path> dotnet <app.dll>
#
# Optional env:
#   SPICA_PREVIEW_EXTRA_ARGS="--no-restore"
#   SPICA_PREVIEW_DEBOUNCE=0.25
#   SPICA_PREVIEW_SCALE=2
#   SPICA_PREVIEW_FRAMES=8
set -euo pipefail

PROJECT_DIR="${1:-}"
SHOT="${2:-/tmp/spica-preview.bmp}"
if [[ -z "$PROJECT_DIR" ]]; then
  echo "usage: $0 <project-dir> [shot-path]" >&2
  exit 2
fi

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

CSPROJ="$(find "$PROJECT_DIR" -maxdepth 1 -name '*.csproj' | head -n 1)"
if [[ -z "$CSPROJ" ]]; then
  echo "no .csproj found in $PROJECT_DIR" >&2
  exit 2
fi

DLL="$(dirname "$CSPROJ")/bin/Release/net10.0/$(basename "$CSPROJ" .csproj).dll"
DEBOUNCE="${SPICA_PREVIEW_DEBOUNCE:-0.25}"
EXTRA_BUILD_ARGS="${SPICA_PREVIEW_EXTRA_ARGS:---no-restore}"
SCALE="${SPICA_PREVIEW_SCALE:-}"
FRAMES="${SPICA_PREVIEW_FRAMES:-}"

render() {
  local started
  started=$(python3 -c 'import time; print(time.time())')
  echo "[spica-preview] build..."
  dotnet build "$CSPROJ" -c Release $EXTRA_BUILD_ARGS >/tmp/spica-preview-build.log 2>&1 || {
    echo "[spica-preview] BUILD FAILED"
    tail -40 /tmp/spica-preview-build.log
    return 1
  }
  echo "[spica-preview] render -> $SHOT"
  env SPICA_HEADLESS=1 SPICA_SHOT="$SHOT" \
    ${SCALE:+SPICA_SCALE="$SCALE"} \
    ${FRAMES:+SPICA_FRAMES="$FRAMES"} \
    dotnet "$DLL" >/tmp/spica-preview-render.log 2>&1 || {
      echo "[spica-preview] RENDER FAILED"
      tail -40 /tmp/spica-preview-render.log
      return 1
    }
  python3 - "$started" <<'PYEOF'
import sys, time
print(f"[spica-preview] done in {time.time()-float(sys.argv[1]):.2f}s")
PYEOF
}

render || true

echo "[spica-preview] watching $PROJECT_DIR ..."
WATCH_SCRIPT="$(mktemp /tmp/spica-preview-watch.XXXXXX.py)"
cat > "$WATCH_SCRIPT" <<'PYEOF'
import os, sys, time
root = os.path.abspath(sys.argv[1])
debounce = float(sys.argv[2])
state = {}
extensions = ('.cs', '.axaml', '.json', '.props', '.csproj', '.png', '.webp', '.jpg')
while True:
    snapshot = {}
    for base, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in {'bin', 'obj'}]
        for name in files:
            if name.endswith(extensions):
                fp = os.path.join(base, name)
                try:
                    snapshot[fp] = os.stat(fp).st_mtime_ns
                except OSError:
                    pass
    if state and snapshot != state:
        print('changed', flush=True)
        state = snapshot
        time.sleep(debounce)
    else:
        state = snapshot
    time.sleep(0.2)
PYEOF

while read -r _changed; do
  render || true
done < <(python3 "$WATCH_SCRIPT" "$PROJECT_DIR" "$DEBOUNCE")
