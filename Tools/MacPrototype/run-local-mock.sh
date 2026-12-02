#!/bin/sh
# Runs A15 against the FUMI-43 simulated OpenAI service, bound only to loopback.
# Usage: sh Tools/MacPrototype/run-local-mock.sh OUTDIR PORT
set -eu
SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(CDPATH= cd -- "$SCRIPT_DIR/../.." && pwd)
OUT=$1
PORT=$2
case "$PORT" in
    ''|*[!0-9]*) echo "Port must be numeric." >&2; exit 1 ;;
esac
[ "$PORT" -ge 1024 ] && [ "$PORT" -le 65535 ] || { echo "Use a port from 1024 to 65535." >&2; exit 1; }
mkdir "$OUT"
OUT=$(CDPATH= cd -- "$OUT" && pwd)
if lsof -nP -iTCP:"$PORT" -sTCP:LISTEN >/dev/null 2>&1; then
    echo "Port $PORT is already in use." >&2
    exit 1
fi
sh "$REPO_ROOT/Tools/LlmStreamingProbe/run.sh" --serve --port "$PORT" > "$OUT/mock.log" 2>&1 &
MOCK_PID=$!
trap 'kill "$MOCK_PID" 2>/dev/null || true; wait "$MOCK_PID" 2>/dev/null || true' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
elapsed=0
until grep -Fq "Listening on http://localhost:$PORT (loopback only" "$OUT/mock.log"; do
    if ! kill -0 "$MOCK_PID" 2>/dev/null || [ "$elapsed" -ge 30 ]; then
        echo "Mock service did not start. See $OUT/mock.log." >&2
        exit 1
    fi
    sleep 1
    elapsed=$((elapsed + 1))
done
lsof -nP -a -p "$MOCK_PID" -iTCP:"$PORT" -sTCP:LISTEN > "$OUT/listeners.txt"
sed "s|127.0.0.1:PORT/v1|127.0.0.1:$PORT/v1|" \
    "$REPO_ROOT/Verification/FUMI-45/scenarios/a15-local-mock.txt" > "$OUT/a15-local-mock.txt"
XIAOSU_LOOPBACK_ONLY=1 sh "$SCRIPT_DIR/run-scenario.sh" "$OUT/a15-local-mock.txt" "$OUT" 100
