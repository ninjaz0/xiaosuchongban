#!/bin/sh
# A05 window-follow check: injects the pet drag and operates only the fixture window.
# Usage: sh Tools/MacPrototype/run-window-follow.sh NEW_OUTDIR [--record]
set -eu
SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(CDPATH= cd -- "$SCRIPT_DIR/../.." && pwd)
OUT=$1
RECORD=${2:-}
case "$RECORD" in ''|--record) ;; *) echo "Expected --record" >&2; exit 2;; esac
mkdir -p "$(dirname -- "$OUT")"
mkdir "$OUT"
OUT=$(CDPATH= cd -- "$OUT" && pwd)
HELPER="$OUT/testwindow"
PIDFILE="$OUT/window.pid"
SCENARIO="$OUT/a05-window-follow.txt"
swiftc -O "$SCRIPT_DIR/TestWindow.swift" -o "$HELPER"
if [ -n "$RECORD" ]; then
    swiftc -O -parse-as-library "$SCRIPT_DIR/RecordFollow.swift" -o "$OUT/record-follow"
fi
"$HELPER" "$PIDFILE" --controlled > "$OUT/testwindow.log" 2>&1 &
HELPER_PID=$!
RUNNER_PID=
RECORDER_PID=
cleanup() {
    if [ -n "$RECORDER_PID" ]; then
        kill "$RECORDER_PID" 2>/dev/null || true
        wait "$RECORDER_PID" 2>/dev/null || true
    fi
    if [ -n "$RUNNER_PID" ]; then
        kill "$RUNNER_PID" 2>/dev/null || true
        wait "$RUNNER_PID" 2>/dev/null || true
    fi
    kill "$HELPER_PID" 2>/dev/null || true
    wait "$HELPER_PID" 2>/dev/null || true
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

await_file() {
    attempts=0
    while [ ! -s "$1" ]; do
        [ "$attempts" -lt 120 ] && kill -0 "${RUNNER_PID:-$HELPER_PID}" 2>/dev/null ||
            { echo "A05 did not reach $1" >&2; exit 1; }
        sleep 0.25
        attempts=$((attempts + 1))
    done
}

command_window() {
    printf '%s\n' "$1" > "$OUT/window-command.next"
    mv "$OUT/window-command.next" "$OUT/window-command"
}

await_file "$PIDFILE"
while IFS= read -r line; do
    if [ "$line" = 'drag-pet-to-pidfile @WINDOW_PIDFILE@' ]; then
        printf 'drag-pet-to-pidfile %s\n' "$PIDFILE"
    else
        printf '%s\n' "$line"
    fi
done < "$REPO_ROOT/Verification/FUMI-37/scenarios/a05-window-follow.txt" > "$SCENARIO"

sh "$SCRIPT_DIR/run-scenario.sh" "$SCENARIO" "$OUT" 90 &
RUNNER_PID=$!
if [ -n "$RECORD" ]; then
    await_file "$OUT/player.pid"
    "$OUT/record-follow" "$(cat "$OUT/player.pid")" "$HELPER_PID" "$OUT/window-follow.mp4" > "$OUT/recording.log" 2>&1 &
    RECORDER_PID=$!
fi
await_file "$OUT/shots/a05-01-attached.png"
if [ -n "$RECORD" ]; then command_window glide; else command_window move; fi
await_file "$OUT/shots/a05-02-followed.png"
command_window minimize
await_file "$OUT/shots/a05-03-minimized-fell.png"
command_window restore
await_file "$OUT/shots/a05-04-reattached.png"
command_window close
wait "$RUNNER_PID"
RUNNER_PID=
if [ -n "$RECORDER_PID" ]; then
    wait "$RECORDER_PID" || { cat "$OUT/recording.log" >&2; exit 1; }
    RECORDER_PID=
    cat "$OUT/recording.log"
fi
cat "$OUT/testwindow.log"
