#!/bin/sh
# Runs one FUMI-37 verification scenario against the built macOS prototype.
# The app injects pointer input internally and captures only its own frame; the system cursor
# and other applications are not touched. Scenario files live in Verification/FUMI-37/scenarios.
#
# Usage: sh Tools/MacPrototype/run-scenario.sh SCENARIO.txt OUTDIR [TIMEOUT_SECONDS]
#   XIAOSU_DATA=DIR  reuse a data directory (default OUTDIR/data, isolated from real user data)
#   XIAOSU_VIEWPORT=WIDTHxHEIGHT  exercise a real windowed player at this size (UI points)
#   XIAOSU_REAL_INPUT=1  allow the real-input scenario to exercise native menu focus
#   XIAOSU_LOOPBACK_ONLY=1  deny outbound IP except loopback for this player process
set -eu
SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(CDPATH= cd -- "$SCRIPT_DIR/../.." && pwd)
APP="$REPO_ROOT/Build/macOS/XiaosuCompanion.app"
SCENARIO=$(CDPATH= cd -- "$(dirname -- "$1")" && pwd)/$(basename -- "$1")
OUT=$2
TIMEOUT=${3:-240}
DATA=${XIAOSU_DATA:-$OUT/data}

[ -d "$APP" ] || { echo "Build the app first: Xiaosu.EditorTools.MacBuild.Build" >&2; exit 1; }
if pgrep -f '[X]iaosuCompanion\.app/Contents/MacOS/' >/dev/null; then
    echo "A Xiaosu instance is already running. Close it before starting a scenario." >&2
    exit 1
fi
mkdir -p "$OUT/shots" "$DATA"
OUT=$(CDPATH= cd -- "$OUT" && pwd)
DATA=$(CDPATH= cd -- "$DATA" && pwd)
LOG="$OUT/Player.log"
[ ! -e "$LOG" ] || { echo "Use a fresh output directory for each Player.log." >&2; exit 1; }
EXECUTABLE=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$APP/Contents/Info.plist")
set -- "$APP/Contents/MacOS/$EXECUTABLE" -logFile "$LOG" -xiaosuScript "$SCENARIO" -xiaosuShots "$OUT/shots" -xiaosuData "$DATA"
if [ -n "${XIAOSU_VIEWPORT:-}" ]; then
    width=${XIAOSU_VIEWPORT%x*}
    height=${XIAOSU_VIEWPORT#*x}
    case "$width:$height" in *[!0-9:]*|:*|*:) echo "Use WIDTHxHEIGHT for XIAOSU_VIEWPORT" >&2; exit 2;; esac
    if [ "$width"x"$height" != "$XIAOSU_VIEWPORT" ] || [ "$width" -le 0 ] || [ "$height" -le 0 ]; then
        echo "Use WIDTHxHEIGHT for XIAOSU_VIEWPORT" >&2; exit 2
    fi
    set -- "$@" -xiaosuWindowed -screen-fullscreen 0 -screen-width "$width" -screen-height "$height"
fi
if [ "${XIAOSU_REAL_INPUT:-0}" = 1 ]; then
    set -- "$@" -xiaosuRealInput
fi
if [ "${XIAOSU_LOOPBACK_ONLY:-0}" = 1 ]; then
    set -- /usr/bin/sandbox-exec -f "$REPO_ROOT/Verification/FUMI-45/loopback-only.sb" "$@"
fi
"$@" > "$OUT/player-console.log" 2>&1 &
PLAYER_PID=$!
trap 'kill "$PLAYER_PID" 2>/dev/null || true; wait "$PLAYER_PID" 2>/dev/null || true' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
printf '%s\n' "$PLAYER_PID" > "$OUT/player.pid"

elapsed=0
timed_out=0
while kill -0 "$PLAYER_PID" 2>/dev/null; do
    if [ "$elapsed" -ge "$TIMEOUT" ]; then
        echo "Timed out after ${TIMEOUT}s; stopping the app." >&2
        timed_out=1
        kill "$PLAYER_PID" 2>/dev/null || true
        sleep 2
        kill -KILL "$PLAYER_PID" 2>/dev/null || true
        break
    fi
    sleep 1
    elapsed=$((elapsed + 1))
done
player_status=0
wait "$PLAYER_PID" || player_status=$?
trap - EXIT INT TERM
grep -E "\[Xiaosu\]" "$LOG" > "$OUT/automation.log" 2>/dev/null || true
grep -E "Exception|NullReference" "$LOG" > "$OUT/exceptions.log" 2>/dev/null || true
echo "Scenario finished in ${elapsed}s -> $OUT ($(ls "$OUT/shots" | wc -l | tr -d ' ') shots, $(wc -l < "$OUT/exceptions.log" | tr -d ' ') exception lines)"
[ "$timed_out" -eq 0 ] && [ "$player_status" -eq 0 ] &&
    grep -Fq '[Xiaosu][Auto] done' "$OUT/automation.log" &&
    ! grep -Eq '\[Xiaosu\]\[Auto\] (! |unknown command)' "$OUT/automation.log" &&
    [ ! -s "$OUT/exceptions.log" ]
