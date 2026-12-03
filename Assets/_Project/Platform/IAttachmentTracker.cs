using System;

namespace Xiaosu.Platform
{
    /// <summary>
    /// Desktop probing required by <see cref="AttachmentController"/>. Implemented by the
    /// Windows tracker today; the macOS backend can provide its own implementation without
    /// changing the state machine.
    /// </summary>
    internal interface IAttachmentTracker
    {
        bool TryFindTopEdgeTarget(
            WindowPoint petDiscBottom,
            int tolerancePixels,
            out WindowInfo target,
            out int anchorX);

        bool IsTargetAlive(WindowInfo target);

        bool TryGetTargetRect(WindowInfo target, out WindowRect rect);

        bool TryGetWorkArea(IntPtr hwnd, out WindowRect work);

        bool IsTargetZoomed(WindowInfo target);
    }
}
