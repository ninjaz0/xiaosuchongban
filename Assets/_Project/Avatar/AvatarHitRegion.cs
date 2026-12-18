using System;
using System.Collections.Generic;

namespace Xiaosu.Avatar
{
    /// <summary>Axis-aligned rectangle in normalized client space (0..1, y down).</summary>
    public struct AvatarNormalizedRect
    {
        public float MinX;
        public float MinY;
        public float MaxX;
        public float MaxY;

        public bool Contains(float x, float y)
        {
            return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
        }
    }

    /// <summary>
    /// Union of normalized rectangles describing where the avatar can be clicked.
    /// Filled each frame from the active renderer bounds so the desktop window can let
    /// transparent pixels pass through while keeping the character interactive.
    /// </summary>
    public sealed class AvatarHitRegion
    {
        private readonly List<AvatarNormalizedRect> _rects = new List<AvatarNormalizedRect>();

        public int Count
        {
            get { return _rects.Count; }
        }

        public IReadOnlyList<AvatarNormalizedRect> Rects
        {
            get { return _rects; }
        }

        public void Clear()
        {
            _rects.Clear();
        }

        /// <summary>Adds a rectangle clamped to [0, 1]; empty or fully outside rectangles are ignored.</summary>
        public void AddRect(float xMin, float yMin, float xMax, float yMax)
        {
            if (float.IsNaN(xMin) || float.IsNaN(yMin) || float.IsNaN(xMax) || float.IsNaN(yMax)) return;

            if (xMin > xMax)
            {
                float swap = xMin;
                xMin = xMax;
                xMax = swap;
            }

            if (yMin > yMax)
            {
                float swap = yMin;
                yMin = yMax;
                yMax = swap;
            }

            if (xMin < 0f) xMin = 0f;
            if (yMin < 0f) yMin = 0f;
            if (xMax > 1f) xMax = 1f;
            if (yMax > 1f) yMax = 1f;

            if (xMax <= xMin || yMax <= yMin) return;

            _rects.Add(new AvatarNormalizedRect
            {
                MinX = xMin,
                MinY = yMin,
                MaxX = xMax,
                MaxY = yMax
            });
        }

        public bool Contains(float normalizedX, float normalizedY)
        {
            if (float.IsNaN(normalizedX) || float.IsNaN(normalizedY)) return false;
            if (normalizedX < 0f || normalizedX > 1f || normalizedY < 0f || normalizedY > 1f) return false;

            for (int i = 0; i < _rects.Count; i++)
            {
                if (_rects[i].Contains(normalizedX, normalizedY)) return true;
            }

            return false;
        }
    }
}
