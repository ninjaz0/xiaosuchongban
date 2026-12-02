using System;

namespace Xiaosu.Platform
{
    /// <summary>Rectangle in overlay pixels, origin at the bottom-left corner (same space as Unity screen coordinates).</summary>
    [Serializable]
    public struct DesktopRect
    {
        public float X;
        public float Y;
        public float Width;
        public float Height;

        public DesktopRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public float Top => Y + Height;
        public float Right => X + Width;
        public bool Contains(float x, float y) => x >= X && x <= Right && y >= Y && y <= Top;
    }

    /// <summary>Another application's window. Only position and on-screen state are known, never its title or content.</summary>
    public struct TrackedWindow
    {
        public int WindowId;
        public int ProcessId;
        public DesktopRect Frame;
    }

    public enum TrackedWindowState
    {
        Gone = 0,
        OnScreen = 1,
        OffScreen = 2
    }

    /// <summary>Commands from the menu bar item. Values match the order of titles passed to ConfigureMenu.</summary>
    public enum DesktopCommand
    {
        None = 0,
        OpenChat = 1,
        Focus = 2,
        ToggleMute = 3,
        TogglePause = 4,
        OpenProfile = 5,
        Quit = 6
    }

    /// <summary>
    /// Desktop presence for the companion: a transparent overlay that only takes clicks on the pet
    /// and on open panels, plus read-only window tracking for DESK-02.
    /// </summary>
    [Flags]
    public enum DesktopPreferences { Standard = 0, Dark = 1, ReduceMotion = 2 }

    public interface IDesktopOverlay : IDesktopWindow
    {
        /// <summary>False when running in the Editor or on an unsupported platform.</summary>
        bool IsNative { get; }
        bool Initialize(bool alwaysOnTop);
        DesktopPreferences Preferences { get; }
        float BackingScale { get; }
        /// <summary>Usable desktop area excluding menu bar and Dock.</summary>
        DesktopRect VisibleArea { get; }
        bool TryGetPointer(out float x, out float y, out bool primaryDown);
        /// <summary>Fills buffer with other apps' on-screen windows, front to back. Returns the count.</summary>
        int ListWindows(TrackedWindow[] buffer);
        TrackedWindowState QueryWindow(int windowId, out DesktopRect frame);
        void ConfigureMenu(string[] titles);
        DesktopCommand PollCommand();
        void SetMenuTitle(DesktopCommand command, string title);
        void SetMenuChecked(DesktopCommand command, bool isChecked);
        void ActivateSelf();
        /// <summary>Hands keyboard focus back to the app the user was using.</summary>
        void ReturnFocus();
        bool IsActive { get; }
    }
}
