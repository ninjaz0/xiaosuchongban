using System;

namespace Xiaosu.Platform
{
    /// <summary>
    /// Minimal window surface the attachment state machine drives. Deliberately free of
    /// Win32/Unity types so Windows and macOS backends (and EditMode tests) can share the
    /// same Free/Attached/Falling logic.
    /// </summary>
    internal interface IAttachmentWindow
    {
        bool IsInitialized { get; }

        float DpiScale { get; }

        IntPtr Hwnd { get; }

        bool TryGetWindowRect(out WindowRect rect);

        bool TryGetClientRect(out WindowRect rect);

        /// <summary>Screen coordinates of the client area's (0,0) corner.</summary>
        bool TryGetClientOrigin(out WindowPoint origin);

        void MoveTo(int x, int y);
    }
}
