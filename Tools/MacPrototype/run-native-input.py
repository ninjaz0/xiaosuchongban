#!/usr/bin/env python3
"""A05 verification scoped to one fixture and one packaged Xiaosu process."""

import argparse
import os
from pathlib import Path
import plistlib
import re
import shutil
import signal
import subprocess
import sys
import time

TOOLS = Path(__file__).resolve().parent
SCENARIO = TOOLS.parents[1] / "Verification/FUMI-45/scenarios/a05-real-input.txt"
RECT = r"\(([-\d.]+), ([-\d.]+), ([-\d.]+), ([-\d.]+)\)"


def await_match(path, pattern, process, *, after=0):
    deadline = time.monotonic() + 25
    while time.monotonic() < deadline and process.poll() is None:
        if path.is_file():
            match = re.search(pattern, path.read_text(encoding="utf-8", errors="replace")[after:])
            if match:
                return match
        time.sleep(0.125)
    raise RuntimeError(f"Timed out waiting for {pattern} in {path}")


def stop(process):
    if process is None or process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait()


def run(out, seed, foreground, include_drag):
    fixture = runner = None
    fixture_log = out / "testwindow.log"
    player_log = out / "Player.log"
    shots = out / "shots"
    scenario = SCENARIO
    if foreground and not include_drag:
        before_drag, marker, _ = SCENARIO.read_text(encoding="utf-8").partition("\ncheckpoint attach\n")
        if not marker:
            raise RuntimeError("Missing drag checkpoint in the A05 scenario.")
        scenario = out / "a05-system-input.txt"
        scenario.write_text(before_drag + "\nquit\n", encoding="utf-8")
    fixture_app = out / "Xiaosu Input Fixture.app"
    testwindow = fixture_app / "Contents/MacOS/testwindow" if foreground else out / "testwindow"
    if foreground:
        testwindow.parent.mkdir(parents=True)
        (fixture_app / "Contents/Info.plist").write_bytes(plistlib.dumps({
            "CFBundleIdentifier": "com.xiaosu.verification.fixture", "CFBundleExecutable": "testwindow",
            "CFBundleName": "Xiaosu Input Fixture", "CFBundlePackageType": "APPL",
            "NSPrincipalClass": "NSApplication",
        }))
    mouse = out / "mouse-input"
    for source, binary in (("TestWindow.swift", testwindow), ("MouseInput.swift", mouse)):
        subprocess.run(["swiftc", "-O", str(TOOLS / source), "-o", str(binary)], check=True)
    shutil.copytree(seed, out / "data", ignore=shutil.ignore_patterns(".companion-lock"))

    with (out / "guard.log").open("w", encoding="utf-8", buffering=1) as log, \
            fixture_log.open("w", encoding="utf-8") as fixture_output, \
            (out / "runner.log").open("w", encoding="utf-8") as player_output:
        def guard_command(action, *args):
            result = subprocess.run([str(mouse), action, *map(str, args)], text=True,
                                    capture_output=True, timeout=10)
            log.write(f"{action} exit={result.returncode}\n{result.stderr}{result.stdout}")
            if result.returncode:
                raise RuntimeError(result.stderr.strip())
            return result.stdout.strip()

        def fixture_command(command, point, *, inspect=False):
            guard_command("inspect" if inspect else "check", *owners, *point)
            offset = fixture_log.stat().st_size
            (out / "window-command.next").write_text(command + "\n", encoding="utf-8")
            (out / "window-command.next").replace(out / "window-command")
            return await_match(fixture_log, f"command={command} frame={RECT}", fixture, after=offset)

        def checkpoint(name):
            await_match(player_log, rf"\[Xiaosu\]\[Auto\] > checkpoint {name}\n", runner)

        def release(name):
            (shots / f".ready-{name}").touch()

        try:
            anchor = guard_command("arm").split()
            if foreground:
                def end_input(signum, frame):
                    raise RuntimeError("Foreground input window reached its 40-second limit.")
                signal.signal(signal.SIGALRM, end_input)
                signal.alarm(40)
            fixture = subprocess.Popen([str(testwindow), str(out / "window.pid"), "--controlled-with-backing",
                                        *(["--foreground"] if foreground else [])],
                                       stdout=fixture_output, stderr=subprocess.STDOUT)
            window = await_match(fixture_log, f"controlled ready target=(\\d+) backing=(\\d+) frame={RECT}", fixture)
            target, backing = window.group(1, 2)
            x, y, w, h = map(float, window.groups()[2:])
            runner = subprocess.Popen(["sh", str(TOOLS / "run-scenario.sh"), str(scenario), str(out), "180"],
                                      stdout=player_output, stderr=subprocess.STDOUT,
                                      env={**os.environ, "XIAOSU_REAL_INPUT": "1", "XIAOSU_DATA": str(out / "data")})
            checkpoint("transparent")
            overlay = await_match(player_log, r"overlay native=True scale=([\d.]+) screen=(\d+)x(\d+)", runner)
            scale = float(overlay[1])
            screen_top = int(overlay[3]) / scale
            player = int((out / "player.pid").read_text())
            owners = (fixture.pid, target, backing, player, *anchor)

            # Points are derived from the two owned windows, never from a desktop screenshot.
            fixture_point = (x + 0.18 * w, screen_top - y - h / 2)
            if foreground:
                # Activate only the bundle we just created. Window ownership is verified after
                # activation and before the first mouse or keyboard event.
                subprocess.run(["open", "-a", str(fixture_app)], check=True, timeout=4)
                offset = fixture_log.stat().st_size
                (out / "window-command.next").write_text("activate\n", encoding="utf-8")
                (out / "window-command.next").replace(out / "window-command")
                await_match(fixture_log, f"command=activate frame={RECT}", fixture, after=offset)
            else:
                fixture_command("activate", fixture_point, inspect=True)
            time.sleep(0.3)
            guard_command("check", *owners, *fixture_point)
            offset = fixture_log.stat().st_size
            prefix = "os-" if foreground else ""
            guard_command(prefix + "fixture-click", *owners, *fixture_point)
            if foreground:
                await_match(fixture_log, f"mouse-down id={target} ", fixture, after=offset)
            release("transparent")

            checkpoint("pet")
            position = await_match(player_log, r"feet=\(([-\d]+),([-\d]+)\) petCenter=\(([-\d]+),([-\d]+)\)", runner)
            pet = (int(position[3]) / scale, screen_top - int(position[4]) / scale)
            pet_height = (int(position[4]) - int(position[2])) / scale
            guard_command(prefix + "pet-click", *owners, *pet)
            if foreground:
                await_match(player_log, r"pet click input=real", runner)
                offset = fixture_log.stat().st_size
                guard_command("focus-key", *owners, *fixture_point)
                await_match(fixture_log, rf"focus-probe id={target} key=true active=true", fixture, after=offset)
            release("pet")

            checkpoint("chat")
            guard_command("menu", *owners, *fixture_point, "和晓苏说话")
            time.sleep(0.25)
            guard_command("check", *owners, *fixture_point)
            release("chat")
            checkpoint("chat-closed")
            guard_command("check", *owners, *fixture_point)
            release("chat-closed")
            for stage, title in (("mute", "静音"), ("pause", "暂停")):
                checkpoint(stage)
                guard_command("menu", *owners, *fixture_point, title)
                release(stage)

            if foreground and not include_drag:
                status = runner.wait(timeout=10)
                states = player_log.read_text(encoding="utf-8", errors="replace")
                if not all(flag in states for flag in ("chatOpen=True", "muted=True", "paused=True")):
                    raise RuntimeError("One of the three menu actions was not observed in the player.")
                if fixture_log.read_text(encoding="utf-8").count("mouse-down id=") != 1:
                    raise RuntimeError("Expected the fixture to receive just the transparent-area click.")
                return status

            checkpoint("attach")
            if foreground:
                guard_command("check", *owners, *fixture_point)
                subprocess.run(["open", "-a", str(fixture_app)], check=True, timeout=4)
                fixture_command("activate", fixture_point)
                time.sleep(0.2)
            seat = (x + 0.62 * w, screen_top - y - h - pet_height)
            guard_command(prefix + "pet-drag", *owners, *pet, *seat)
            release("attach")

            checkpoint("move")
            fixture_command("move", fixture_point)
            time.sleep(0.6)
            release("move")

            checkpoint("minimize")
            fixture_command("minimize", fixture_point)
            time.sleep(1.8)
            release("minimize")

            checkpoint("close")
            fixture_command("restore", fixture_point)
            time.sleep(1.0)
            fixture_command("close", fixture_point)
            time.sleep(1.2)
            release("close")
            return runner.wait(timeout=20)
        finally:
            if foreground:
                signal.alarm(0)
            stop(runner)
            stop(fixture)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("outdir", type=Path)
    parser.add_argument("seed", type=Path, help="synthetic A01 data directory to copy for this run")
    parser.add_argument("--foreground", action="store_true",
                        help="activate the owned fixture and check WindowServer delivery with the user's mouse available")
    parser.add_argument("--include-drag", action="store_true",
                        help="also attempt WindowServer drag and window operations during the foreground check")
    args = parser.parse_args()
    if args.include_drag and not args.foreground:
        parser.error("--include-drag requires --foreground")
    args.outdir.mkdir(parents=True)
    try:
        sys.exit(run(args.outdir.resolve(), args.seed.resolve(), args.foreground, args.include_drag))
    except (RuntimeError, subprocess.SubprocessError) as error:
        sys.exit(str(error))
