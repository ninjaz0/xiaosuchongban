using UnityEngine;

namespace Xiaosu.Platform.Desktop
{
    /// <summary>
    /// Fallback for the Unity Editor and unsupported players: the companion renders inside a normal
    /// window, the pointer comes from Unity input, and there is no window tracking or menu bar item.
    /// </summary>
    public sealed class WindowedDesktopOverlay : IDesktopOverlay
    {
        public bool IsNative => false;
        public bool Initialize(bool alwaysOnTop) => true;
        public DesktopPreferences Preferences => DesktopPreferences.Standard;
        public float BackingScale => 1f;
        public DesktopRect VisibleArea
        {
            get { var r = Screen.safeArea; return new DesktopRect(r.x, r.y, r.width, r.height); }
        }
        public bool IsActive => Application.isFocused;

        public bool TryGetPointer(out float x, out float y, out bool primaryDown)
        {
            var position = Input.mousePosition;
            x = position.x;
            y = position.y;
            primaryDown = Input.GetMouseButton(0);
            return true;
        }

        public int ListWindows(TrackedWindow[] buffer) => 0;

        public TrackedWindowState QueryWindow(int windowId, out DesktopRect frame)
        {
            frame = default;
            return TrackedWindowState.Gone;
        }

        public void ConfigureMenu(string[] titles) { }
        public DesktopCommand PollCommand() => DesktopCommand.None;
        public void SetMenuTitle(DesktopCommand command, string title) { }
        public void SetMenuChecked(DesktopCommand command, bool isChecked) { }
        public void ActivateSelf() { }
        public void ReturnFocus() { }
        public void SetAlwaysOnTop(bool enabled) { }
        public void SetClickThrough(bool enabled) { }
        public void Dispose() { }
    }

    public static class DesktopOverlayFactory
    {
        /// <summary>Native overlay in macOS players; windowed fallback in the Editor so the Editor window is never modified.</summary>
        public static IDesktopOverlay Create()
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            return new MacDesktopOverlay();
#else
            return new WindowedDesktopOverlay();
#endif
        }
    }
}
