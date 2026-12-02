using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using Debug = UnityEngine.Debug;

namespace Xiaosu.EditorTools
{
    /// <summary>
    /// Batch build of the macOS desktop prototype.
    /// Unity -batchmode -quit -projectPath . -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile Logs/MacBuild.log
    /// Output: Build/macOS/XiaosuCompanion.app (gitignored).
    /// </summary>
    public static class MacBuild
    {
        public const string OutputPath = "Build/macOS/XiaosuCompanion.app";

        [MenuItem("Xiaosu/Prototype/Build macOS App")]
        public static void Build()
        {
            try
            {
                EnsureNativePlugin();
                ProjectSetup.Run();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ProjectSetup.ScenePath },
                    locationPathName = OutputPath,
                    target = BuildTarget.StandaloneOSX,
                    options = BuildOptions.None
                });
                var summary = report.summary;
                Debug.Log($"[Xiaosu] Build {summary.result}: {summary.outputPath} · {summary.totalSize / (1024f * 1024f):0.0} MB · {summary.totalTime.TotalSeconds:0}s · errors {summary.totalErrors}");
                if (summary.result != BuildResult.Succeeded) Exit(1);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Exit(1);
            }
        }

        /// <summary>Rebuilds Assets/Plugins/macOS/XiaosuDesktop.bundle when the Objective-C source is newer.</summary>
        private static void EnsureNativePlugin()
        {
            var root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            var source = Path.Combine(root, "Native/macOS/XiaosuDesktop.m");
            var binary = Path.Combine(root, ProjectSetup.PluginPath, "Contents/MacOS/XiaosuDesktop");
            if (!File.Exists(source)) return;
            if (File.Exists(binary) && File.GetLastWriteTimeUtc(binary) >= File.GetLastWriteTimeUtc(source)) return;
            var output = Run("/bin/sh", $"\"{Path.Combine(root, "Tools/MacPlugin/build.sh")}\"", root, out var exitCode);
            Debug.Log("[Xiaosu] Native plugin build:\n" + output);
            if (exitCode != 0) throw new InvalidOperationException("Native plugin build failed.");
            AssetDatabase.Refresh();
        }

        /// <summary>No Dock icon: the companion lives on the desktop and in the menu bar. Re-sign after editing Info.plist.</summary>
        [PostProcessBuild(100)]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.StandaloneOSX) return;
            var plist = Path.Combine(path, "Contents", "Info.plist");
            if (!File.Exists(plist)) return;
            var text = File.ReadAllText(plist);
            if (!text.Contains("<key>LSUIElement</key>"))
            {
                var index = text.LastIndexOf("</dict>", StringComparison.Ordinal);
                if (index > 0)
                {
                    text = text.Insert(index, "\t<key>LSUIElement</key>\n\t<true/>\n");
                    File.WriteAllText(plist, text);
                }
            }
            var output = Run("/usr/bin/codesign", $"--force --deep --sign - \"{path}\"", Path.GetDirectoryName(path), out var exitCode);
            if (exitCode != 0) Debug.LogWarning("[Xiaosu] Ad-hoc re-sign failed: " + output);
        }

        private static string Run(string file, string arguments, string workingDirectory, out int exitCode)
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using (var process = Process.Start(info))
            {
                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                exitCode = process.ExitCode;
                return stdout + stderr;
            }
        }

        private static void Exit(int code)
        {
            if (UnityEngine.Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
