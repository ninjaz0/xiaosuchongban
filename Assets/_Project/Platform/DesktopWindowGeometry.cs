using System;

namespace Xiaosu.Platform
{
    /// <summary>
    /// Pure geometry helpers shared by the native backend and EditMode tests.
    /// No UnityEngine and no P/Invoke here.
    /// </summary>
    public static class DesktopWindowGeometry
    {
        public static bool IsTopEdgeCandidate(
            WindowInfo info,
            int petCenterX,
            int petDiscBottom,
            int tolerancePixels)
        {
            if (!info.IsVisible || info.IsMinimized || info.IsCloaked) return false;
            if (petCenterX < info.Rect.Left || petCenterX >= info.Rect.Right) return false;
            return Math.Abs(info.Rect.Top - petDiscBottom) <= tolerancePixels;
        }

        /// <summary>
        /// True when any higher Z-order rect covers <paramref name="point"/>. Used instead of
        /// WindowFromPoint so a topmost pet window (or a click-through-disabled own window)
        /// cannot mask the real target.
        /// </summary>
        public static bool IsOccluded(System.Collections.Generic.IList<WindowRect> higherWindows, WindowPoint point)
        {
            if (higherWindows == null) return false;
            for (int i = 0; i < higherWindows.Count; i++)
            {
                if (higherWindows[i].Contains(point)) return true;
            }
            return false;
        }

        public static int ClampAnchor(int anchorX, int targetWidth)
        {
            if (targetWidth < 0) targetWidth = 0;
            if (anchorX < 0) return 0;
            if (anchorX > targetWidth) return targetWidth;
            return anchorX;
        }

        public static WindowPoint ComputeFollowPosition(
            WindowRect targetRect,
            int anchorX,
            int centerOffsetX,
            int bottomOffsetY)
        {
            int clamped = ClampAnchor(anchorX, targetRect.Width);
            return new WindowPoint(
                targetRect.Left + clamped - centerOffsetX,
                targetRect.Top - bottomOffsetY);
        }

        public static WindowPoint ComputeFallEnd(
            WindowRect windowRect,
            WindowRect workArea,
            int petDiscBottomOffset)
        {
            int maxX = workArea.Right - windowRect.Width;
            int x = windowRect.Left;
            if (x < workArea.Left) x = workArea.Left;
            if (x > maxX) x = maxX;
            return new WindowPoint(x, workArea.Bottom - petDiscBottomOffset);
        }

        public static int ComputeHitRadius(int clientWidth, int clientHeight, float hitRadiusRatio)
        {
            int radius = (int)Math.Round(clientHeight * hitRadiusRatio) + 2;
            int maxRadius = Math.Min(clientWidth, clientHeight) / 2;
            if (radius > maxRadius) radius = maxRadius;
            if (radius < 1) radius = 1;
            return radius;
        }

        /// <summary>Visual disc bottom relative to the client top (default 0.75 for a 50% disc).</summary>
        public static int PetDiscBottomOffset(int clientHeight, float hitRadiusRatio)
        {
            return (int)Math.Round(clientHeight * (0.5f + hitRadiusRatio));
        }

        /// <summary>
        /// Pet bottom offset from the client top in pixels. Uses the explicit DIP offset
        /// when configured (full-body avatar), otherwise the legacy disc formula.
        /// </summary>
        public static int PetBottomOffsetPixels(int clientHeight, float dpiScale, DesktopWindowSettings settings)
        {
            if (settings != null && settings.PetBottomOffsetDip > 0)
            {
                if (dpiScale <= 0f) dpiScale = 1f;
                return (int)Math.Round(settings.PetBottomOffsetDip * dpiScale);
            }

            float ratio = settings != null ? settings.HitRadiusRatio : 0.25f;
            return PetDiscBottomOffset(clientHeight, ratio);
        }

        /// <summary>
        /// Pure hit test shared by the Windows backend and EditMode tests.
        /// Dynamic mode delegates to <see cref="DesktopWindowSettings.HitTestClientPixels"/>;
        /// when no callback is configured it falls back to the legacy circular disc.
        /// </summary>
        public static bool IsClientPointHit(
            DesktopWindowSettings settings,
            int clientWidth,
            int clientHeight,
            float clientX,
            float clientY)
        {
            if (settings == null || clientWidth <= 0 || clientHeight <= 0) return false;
            if (clientX < 0f || clientY < 0f || clientX >= clientWidth || clientY >= clientHeight) return false;

            if (settings.HitTestMode == DesktopWindowHitTestMode.Dynamic &&
                settings.HitTestClientPixels != null)
            {
                return settings.HitTestClientPixels(clientX, clientY);
            }

            float cx = clientWidth * 0.5f;
            float cy = clientHeight * 0.5f;
            int radius = ComputeHitRadius(clientWidth, clientHeight, settings.HitRadiusRatio);
            float dx = clientX - cx;
            float dy = clientY - cy;
            return dx * dx + dy * dy <= (float)radius * radius;
        }
    }
}
