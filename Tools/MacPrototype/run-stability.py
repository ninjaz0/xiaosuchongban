#!/usr/bin/env python3
"""Launch the A19 Player with open and sample its RSS and CPU every 12 seconds."""

import argparse
from collections import Counter
import csv
from datetime import datetime, timezone
import os
from pathlib import Path
import re
import signal
import subprocess
import time

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "Build/macOS/XiaosuCompanion.app"
SCENARIO = ROOT / "Verification/FUMI-45/scenarios/a19-stability.txt"
WARM_SCENARIO = ROOT / "Verification/FUMI-37/scenarios/a08-restore.txt"
PLAYER_PATTERN = r"[X]iaosuCompanion\.app/Contents/MacOS/"
INTERVAL = 12


def player_pids():
    result = subprocess.run(["pgrep", "-f", PLAYER_PATTERN], capture_output=True, text=True)
    return [int(pid) for pid in result.stdout.split()]


def write_player_evidence(out, player_log, warm):
    if not player_log.is_file():
        return False
    lines = player_log.read_text(encoding="utf-8", errors="replace").splitlines()
    (out / "automation.log").write_text(
        "".join(f"{line}\n" for line in lines if "[Xiaosu]" in line), encoding="utf-8")
    exceptions = [line for line in lines if re.search(r"Exception|NullReference|Crash!!!", line)]
    (out / "exceptions.log").write_text("".join(f"{line}\n" for line in exceptions), encoding="utf-8")
    clean = any("[Xiaosu][Auto] done" in line for line in lines) and not exceptions and not any(
        "[Xiaosu][Auto] ! " in line or "[Xiaosu][Auto] unknown command" in line for line in lines)
    if warm:
        return clean
    turns = re.findall(r"\[Xiaosu\]\[Auto\] chat-result status=(\w+) safety=(\w*)", "\n".join(lines))
    counts = Counter(status for status, _ in turns)
    emergencies = sum(safety == "EmergencyHelp" for _, safety in turns)
    cancel_commands = sum(line == "[Xiaosu][Auto] > chat-cancel" for line in lines)
    with (out / "resources.csv").open(newline="", encoding="utf-8") as samples:
        markers = {row["sample"]: float(row["elapsed_s"]) for row in csv.DictReader(samples)
                   if row["sample"] in {"idle-start", "idle-end"}}
    standby = markers.get("idle-end", 0) - markers.get("idle-start", 0)
    (out / "checks.txt").write_text(
        f"turns={len(turns)} {dict(counts)} cancel_commands={cancel_commands} "
        f"emergency={emergencies} standby_s={standby:.3f}\n",
        encoding="utf-8")
    return (clean and len(turns) == counts["Completed"] + counts["Cancelled"] == 100
            and 0 < counts["Cancelled"] <= cancel_commands and emergencies == 1 and standby >= 1200)


def observe(out, player_log, open_args, executable, warm):
    pid = None
    reader = None
    phase = "startup"
    next_sample = None
    began = time.monotonic()
    opened = datetime.now(timezone.utc).isoformat()
    with (out / "startup.log").open("w", encoding="utf-8", buffering=1) as startup, \
            (out / "resources.csv").open("w", encoding="utf-8", newline="", buffering=1) as samples:
        rows = csv.writer(samples)
        rows.writerow(["utc", "elapsed_s", "pid", "phase", "sample", "rss_kib", "cpu_pct"])

        def record(kind):
            result = subprocess.run(["ps", "-o", "rss=,%cpu=", "-p", str(pid)], capture_output=True, text=True)
            if result.returncode == 0 and len(result.stdout.split()) == 2:
                rss, cpu = result.stdout.split()
                rows.writerow([datetime.now(timezone.utc).isoformat(), f"{time.monotonic() - began:.3f}",
                               pid, phase, kind, rss, cpu])

        def is_our_player(candidate):
            result = subprocess.run(["ps", "-o", "comm=", "-p", str(candidate)],
                                    capture_output=True, text=True)
            return result.returncode == 0 and result.stdout.strip() == str(executable)

        try:
            startup.write(f"open utc={opened} poll_interval_s=0.05\n")
            subprocess.run(open_args, check=True, timeout=15)
            while time.monotonic() - began < 1800:
                if pid is None:
                    pid = next((candidate for candidate in player_pids() if is_our_player(candidate)), None)
                    if pid is not None:
                        startup.write(f"pid={pid}\n")
                        (out / "player.pid").write_text(f"{pid}\n")
                elif not is_our_player(pid):
                    break

                if reader is None and player_log.exists():
                    reader = player_log.open(encoding="utf-8", errors="replace")
                if reader is not None and pid is not None:
                    while True:
                        position = reader.tell()
                        line = reader.readline()
                        if not line.endswith("\n"):
                            reader.seek(position)
                            break
                        if next_sample is None and "[Xiaosu] Desktop overlay" in line:
                            elapsed = time.monotonic() - began
                            startup.write(f"overlay elapsed_s={elapsed:.3f} {line}")
                            record("overlay")
                            next_sample = time.monotonic() + INTERVAL
                        if "[Xiaosu][Auto] > mark " in line:
                            marker = line.split(" > mark ", 1)[1].strip()
                            phase = {"load-start": "load", "timers-start": "focus-rest", "idle-start": "standby",
                                     "idle-end": "standby-end"}[marker]
                            record(marker)

                if next_sample is None and time.monotonic() - began > 45:
                    raise RuntimeError("Player did not initialize its overlay within 45 s.")
                if next_sample is not None and time.monotonic() >= next_sample:
                    record("periodic")
                    next_sample += INTERVAL
                time.sleep(0.05 if next_sample is None else 0.25)
            else:
                raise RuntimeError("Stability run exceeded 1800 s.")
        finally:
            if reader is not None:
                reader.close()
            if pid is not None and is_our_player(pid):
                os.kill(pid, signal.SIGTERM)
                for _ in range(20):
                    time.sleep(0.1)
                    if not is_our_player(pid):
                        break
                else:
                    os.kill(pid, signal.SIGKILL)
            clean = write_player_evidence(out, player_log, warm)

    if not clean:
        print(f"Scenario did not finish cleanly. See {out / 'automation.log'}.", flush=True)
        return 1
    print(f"Stability scenario and resource sampling finished in {time.monotonic() - began:.1f}s -> {out}")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("outdir", type=Path)
    parser.add_argument("--warm-from", type=Path, help="reuse the archived data directory from one fresh run")
    args = parser.parse_args()
    if player_pids():
        raise SystemExit("A Xiaosu instance is already running. Close it before starting A19.")
    plist = APP / "Contents/Info.plist"
    executable_name = subprocess.check_output(
        ["/usr/libexec/PlistBuddy", "-c", "Print :CFBundleExecutable", str(plist)], text=True).strip()
    executable = APP / "Contents/MacOS" / executable_name
    out = args.outdir.resolve()
    data = args.warm_from.resolve() if args.warm_from else out / "data"
    if args.warm_from and not (data / "egg.json").is_file():
        parser.error("--warm-from must be the synthetic data directory of a prior run")
    out.mkdir(parents=True)
    (out / "shots").mkdir()
    if not args.warm_from:
        data.mkdir()
    player_log = out / "Player.log"
    scenario = WARM_SCENARIO if args.warm_from else SCENARIO
    open_args = ["open", "-g", "-n", str(APP), "--args", "-logFile", str(player_log),
                 "-xiaosuScript", str(scenario), "-xiaosuShots", str(out / "shots"),
                 "-xiaosuData", str(data)]
    return observe(out, player_log, open_args, executable, warm=bool(args.warm_from))


def terminate(signum, frame):
    raise KeyboardInterrupt


if __name__ == "__main__":
    signal.signal(signal.SIGTERM, terminate)
    raise SystemExit(main())
