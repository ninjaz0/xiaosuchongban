using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Xiaosu.Bootstrap.Desktop
{
    /// <summary>
    /// Verification-only script runner, enabled with the launch argument -xiaosuScript FILE.
    /// It drives the same code paths as the pointer and panels, but injects pointer input inside
    /// the app instead of moving the system cursor, and captures only the app's own frame (transparent
    /// elsewhere), so other applications' windows are never clicked or recorded.
    /// Optional -xiaosuShots DIR selects the screenshot folder (defaults to the script's folder).
    /// </summary>
    internal sealed class DesktopAutomation
    {
        public const string ScriptArgument = "-xiaosuScript";
        public const string ShotsArgument = "-xiaosuShots";

        private readonly string[] lines;
        private readonly string shotsDirectory;
        public bool RealInput { get; }

        private DesktopAutomation(string[] lines, string shotsDirectory, bool realInput)
        {
            this.lines = lines;
            this.shotsDirectory = shotsDirectory;
            RealInput = realInput;
        }

        public static DesktopAutomation FromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            var scriptIndex = Array.IndexOf(args, ScriptArgument);
            if (scriptIndex < 0 || scriptIndex + 1 >= args.Length) return null;
            var path = args[scriptIndex + 1];
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[Xiaosu][Auto] Script not found: {path}");
                return null;
            }
            var shotsIndex = Array.IndexOf(args, ShotsArgument);
            var shots = shotsIndex >= 0 && shotsIndex + 1 < args.Length ? args[shotsIndex + 1] : Path.GetDirectoryName(path);
            Directory.CreateDirectory(shots);
            return new DesktopAutomation(File.ReadAllLines(path), shots, args.Contains("-xiaosuRealInput"));
        }

        public IEnumerator Run(XiaosuDesktopApp app)
        {
            Log($"start · {lines.Length} lines · shots={shotsDirectory}");
            for (var number = 0; number < lines.Length; number++)
            {
                var line = lines[number].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var parts = line.Split(new[] { ' ' }, 2);
                var command = parts[0];
                var argument = parts.Length > 1 ? parts[1].Trim() : string.Empty;
                Log($"> {line}");
                IEnumerator step = null;
                try
                {
                    step = Execute(app, command, argument);
                }
                catch (Exception exception)
                {
                    Log($"! {command} failed: {exception.Message}");
                }
                if (step != null) yield return step;
            }
            Log("done");
        }

        private IEnumerator Execute(XiaosuDesktopApp app, string command, string argument)
        {
            switch (command)
            {
                case "frames": return SampleFrames(app, argument);
                case "wait":
                    return Wait(float.Parse(argument, CultureInfo.InvariantCulture));
                case "mark":
                    return null;
                case "checkpoint":
                    if (!RealInput) throw new InvalidOperationException("checkpoint requires -xiaosuRealInput");
                    return WaitForCheckpoint(argument);
                case "shot":
                    return Shot(argument);
                case "state":
                    Log(app.DescribeState());
                    return null;
                case "chat-transcript":
                    Log(app.DescribeChat());
                    return null;
                case "chat-progress":
                    Log(app.DescribeChatProgress());
                    return null;
                case "chat-wait":
                    return app.WaitForChat(float.Parse(argument, CultureInfo.InvariantCulture));
                case "setting":
                    return WaitForTask(command, app.ApplyAutomationSetting(argument));
                case "check-model":
                    return WaitForTask(command, app.CheckModelForAutomation());
                case "click-pet":
                    return app.SimulateClickOnPet();
                case "click-egg":
                    return app.SimulateClickOnEgg();
                case "drag-pet":
                {
                    var values = argument.Split(' ').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                    return app.SimulateDragPet(new Vector2(values[0], values[1]));
                }
                case "drag-pet-to-window":
                    return app.SimulateDragToFrontWindow();
                case "drag-pet-to-pidfile":
                    return app.SimulateDragToPidWindow(argument);
                case "ensure-companion":
                    return app.EnsureCompanion();
                default:
                    app.RunAutomationCommand(command, argument);
                    return null;
            }
        }

        private static IEnumerator SampleFrames(XiaosuDesktopApp app, string argument)
        {
            var words = SplitWords(argument).ToArray();
            float duration = Mathf.Clamp(float.Parse(words[0], CultureInfo.InvariantCulture), 1, 60);
            bool scrolling = words.Contains("scroll");
            var intervals = new List<double>((int)duration * 150);
            yield return null;
            double start = Time.realtimeSinceStartupAsDouble, previous = start;
            while (previous - start < duration)
            {
                if (scrolling) app.ScrollHistory(Mathf.PingPong((float)(previous - start) * 0.35f, 1));
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                intervals.Add((now - previous) * 1000);
                previous = now;
            }
            intervals.Sort();
            double Percentile(double q) => intervals[Math.Max(0, (int)Math.Ceiling(q * intervals.Count) - 1)];
            Log(FormattableString.Invariant($"frame-sample scroll={scrolling} frames={intervals.Count} seconds={previous-start:F2} fps={intervals.Count/(previous-start):F2} p50Ms={Percentile(.5):F2} p95Ms={Percentile(.95):F2} p99Ms={Percentile(.99):F2} maxMs={intervals[intervals.Count-1]:F2} over33ms={intervals.Count(value => value > 33.34)}"));
        }

        private static IEnumerator Wait(float seconds)
        {
            var until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until) yield return null;
        }

        private static IEnumerator WaitForTask(string command, Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) Log($"! {command} failed: {task.Exception.GetBaseException().Message}");
            else if (task.IsCanceled) Log($"! {command} cancelled");
        }

        private IEnumerator WaitForCheckpoint(string name)
        {
            var path = Path.Combine(shotsDirectory, ".ready-" + name);
            var deadline = Time.realtimeSinceStartupAsDouble + 60;
            while (!File.Exists(path) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (!File.Exists(path)) throw new TimeoutException($"Checkpoint {name} timed out");
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                var file = Path.Combine(shotsDirectory, (string.IsNullOrEmpty(name) ? "shot" : name) + ".png");
                File.WriteAllBytes(file, texture.EncodeToPNG());
                Log($"shot {file} {texture.width}x{texture.height}");
            }
            finally
            {
                UnityEngine.Object.Destroy(texture);
            }
        }

        public static void Log(string message) => Debug.Log("[Xiaosu][Auto] " + message);

        public static IEnumerable<string> SplitWords(string argument) =>
            (argument ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
