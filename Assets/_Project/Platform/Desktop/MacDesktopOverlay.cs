using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Xiaosu.Platform.Desktop
{
    /// <summary>macOS player implementation backed by Assets/Plugins/macOS/XiaosuDesktop.bundle.</summary>
    public sealed class MacDesktopOverlay : IDesktopOverlay
    {
        private const string Library = "XiaosuDesktop";
        private const int MaxWindows = 64;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeWindowInfo
        {
            public int WindowId;
            public int ProcessId;
            public float X;
            public float Y;
            public float Width;
            public float Height;
        }

        [DllImport(Library)] private static extern int XD_Init(int alwaysOnTop);
        [DllImport(Library)] private static extern void XD_Shutdown();
        [DllImport(Library)] private static extern void XD_SetAlwaysOnTop(int enabled);
        [DllImport(Library)] private static extern void XD_SetClickThrough(int enabled);
        [DllImport(Library)] private static extern float XD_GetBackingScale();
        [DllImport(Library)] private static extern void XD_GetVisibleArea(out float x, out float y, out float width, out float height);
        [DllImport(Library)] private static extern int XD_GetPointer(out float x, out float y);
        [DllImport(Library)] private static extern int XD_ListWindows([Out] NativeWindowInfo[] buffer, int capacity);
        [DllImport(Library)] private static extern int XD_QueryWindow(int windowId, out NativeWindowInfo info);
        [DllImport(Library)] private static extern void XD_ConfigureMenu(byte[] utf8Titles);
        [DllImport(Library)] private static extern int XD_PollCommand();
        [DllImport(Library)] private static extern void XD_SetMenuChecked(int command, int isChecked);
        [DllImport(Library)] private static extern void XD_ActivateSelf();
        [DllImport(Library)] private static extern void XD_ReturnFocus();
        [DllImport(Library)] private static extern int XD_IsActive();
        [DllImport(Library)] private static extern int XD_GetLastError(byte[] buffer, int capacity);

        private readonly NativeWindowInfo[] scratch = new NativeWindowInfo[MaxWindows];
        private bool initialized;
        private bool disposed;

        public bool IsNative => initialized;

        public bool Initialize(bool alwaysOnTop)
        {
            if (initialized) return true;
            try
            {
                initialized = XD_Init(alwaysOnTop ? 1 : 0) == 1;
                if (!initialized) Debug.LogWarning($"[Xiaosu] Desktop overlay unavailable: {LastError()}");
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                Debug.LogWarning($"[Xiaosu] Desktop overlay plugin missing: {exception.Message}");
                initialized = false;
            }
            return initialized;
        }

        [DllImport(Library)] private static extern int XD_GetPreferences();
        public DesktopPreferences Preferences => initialized ? (DesktopPreferences)XD_GetPreferences() : DesktopPreferences.Standard;

        public float BackingScale => initialized ? Mathf.Max(1f, XD_GetBackingScale()) : 1f;

        public DesktopRect VisibleArea
        {
            get
            {
                if (!initialized) return new DesktopRect(0, 0, Screen.width, Screen.height);
                XD_GetVisibleArea(out var x, out var y, out var width, out var height);
                return new DesktopRect(x, y, width, height);
            }
        }

        public bool IsActive => initialized && XD_IsActive() == 1;

        public void SetAlwaysOnTop(bool enabled)
        {
            if (initialized) XD_SetAlwaysOnTop(enabled ? 1 : 0);
        }

        public void SetClickThrough(bool enabled)
        {
            if (initialized) XD_SetClickThrough(enabled ? 1 : 0);
        }

        public bool TryGetPointer(out float x, out float y, out bool primaryDown)
        {
            if (!initialized)
            {
                x = y = 0;
                primaryDown = false;
                return false;
            }
            var buttons = XD_GetPointer(out x, out y);
            primaryDown = (buttons & 1) != 0;
            return true;
        }

        public int ListWindows(TrackedWindow[] buffer)
        {
            if (!initialized || buffer == null || buffer.Length == 0) return 0;
            var count = XD_ListWindows(scratch, Math.Min(buffer.Length, scratch.Length));
            for (var i = 0; i < count; i++) buffer[i] = Convert(scratch[i]);
            return count;
        }

        public TrackedWindowState QueryWindow(int windowId, out DesktopRect frame)
        {
            frame = default;
            if (!initialized) return TrackedWindowState.Gone;
            var state = XD_QueryWindow(windowId, out var info);
            if (state != 0) frame = Convert(info).Frame;
            return state == 1 ? TrackedWindowState.OnScreen
                : state == 2 ? TrackedWindowState.OffScreen
                : TrackedWindowState.Gone;
        }

        public void ConfigureMenu(string[] titles)
        {
            if (!initialized || titles == null) return;
            var joined = string.Join("\n", titles) + "\0";
            XD_ConfigureMenu(Encoding.UTF8.GetBytes(joined));
        }

        public DesktopCommand PollCommand()
        {
            if (!initialized) return DesktopCommand.None;
            var value = XD_PollCommand();
            return Enum.IsDefined(typeof(DesktopCommand), value) ? (DesktopCommand)value : DesktopCommand.None;
        }

        [DllImport(Library)] private static extern void XD_SetMenuTitle(int command, byte[] utf8Title);
        public void SetMenuTitle(DesktopCommand command, string title)
        {
            if (initialized) XD_SetMenuTitle((int)command, Encoding.UTF8.GetBytes(title + "\0"));
        }

        public void SetMenuChecked(DesktopCommand command, bool isChecked)
        {
            if (initialized) XD_SetMenuChecked((int)command, isChecked ? 1 : 0);
        }

        public void ActivateSelf()
        {
            if (initialized) XD_ActivateSelf();
        }

        public void ReturnFocus()
        {
            if (initialized) XD_ReturnFocus();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!initialized) return;
            XD_SetClickThrough(0);
            XD_Shutdown();
            initialized = false;
        }

        private static TrackedWindow Convert(NativeWindowInfo info) => new TrackedWindow
        {
            WindowId = info.WindowId,
            ProcessId = info.ProcessId,
            Frame = new DesktopRect(info.X, info.Y, info.Width, info.Height)
        };

        private static string LastError()
        {
            var buffer = new byte[256];
            var length = XD_GetLastError(buffer, buffer.Length);
            return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : "unknown";
        }
    }
}
