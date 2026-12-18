using System;

namespace Xiaosu.Platform
{
    /// <summary>How the desktop window decides which pixels belong to the pet.</summary>
    public enum DesktopWindowHitTestMode
    {
        /// <summary>Legacy FUMI-45 placeholder: circular SetWindowRgn region.</summary>
        Disc = 0,

        /// <summary>
        /// Whole-window DWM alpha plus dynamic WS_EX_LAYERED | WS_EX_TRANSPARENT toggling
        /// driven by <see cref="DesktopWindowSettings.HitTestClientPixels"/> (used for the
        /// full-body VRM avatar, FUMI-46).
        /// </summary>
        Dynamic = 1
    }

    /// <summary>
    /// Platform-independent settings for the desktop pet overlay. Kept in the Platform
    /// assembly (no UnityEngine) so both the native window and tests can use it.
    /// </summary>
    public sealed class DesktopWindowSettings
    {
        /// <summary>Square window size in DIP (96 DPI units). Used when width/height are unset.</summary>
        public int WindowSizeDip = 200;

        /// <summary>Client width in DIP; &lt;= 0 falls back to <see cref="WindowSizeDip"/>.</summary>
        public int WindowWidthDip = 0;

        /// <summary>Client height in DIP; &lt;= 0 falls back to <see cref="WindowSizeDip"/>.</summary>
        public int WindowHeightDip = 0;

        /// <summary>Disc keeps the FUMI-45 circular region; Dynamic enables per-point click-through.</summary>
        public DesktopWindowHitTestMode HitTestMode = DesktopWindowHitTestMode.Disc;

        /// <summary>
        /// Optional hit-test callback for <see cref="DesktopWindowHitTestMode.Dynamic"/>.
        /// Arguments are client pixels (origin top-left); return true when the point is on the avatar.
        /// </summary>
        public Func<float, float, bool> HitTestClientPixels;

        /// <summary>
        /// Bottom of the pet visual measured from the client top in DIP, used for top-edge
        /// attach and fall-to-desktop alignment. 0 keeps the legacy disc formula.
        /// </summary>
        public int PetBottomOffsetDip = 0;

        /// <summary>Initial bottom-right margin in DIP.</summary>
        public int InitialMarginDip = 40;

        /// <summary>
        /// Hit-region radius as a fraction of the client height. The placeholder pet is
        /// 50% of the client height, so 0.25 plus the built-in 2 px tolerance matches it.
        /// </summary>
        public float HitRadiusRatio = 0.25f;

        /// <summary>Top-edge attach tolerance in DIP.</summary>
        public int AttachToleranceDip = 24;

        /// <summary>Click vs drag movement threshold in DIP (Manhattan distance).</summary>
        public float ClickMaxMoveDip = 4f;

        /// <summary>Click vs drag maximum press duration in milliseconds.</summary>
        public int ClickMaxMilliseconds = 300;

        /// <summary>Fall-to-desktop duration in seconds.</summary>
        public float FallDurationSeconds = 0.42f;

        /// <summary>Minimum target window width/height in DIP.</summary>
        public int TargetMinWidthDip = 120;

        public int TargetMinHeightDip = 60;

        public bool EnableQuitHotkey = true;

        public int QuitHotkeyId = 0x5853;

        /// <summary>MOD_CONTROL | MOD_ALT | MOD_NOREPEAT.</summary>
        public uint QuitHotkeyModifiers = 0x4003;

        /// <summary>Virtual key 'Q'.</summary>
        public uint QuitHotkeyVirtualKey = 0x51;

        /// <summary>Unity player top-level window class (Unity 2022/6 on Windows).</summary>
        public string WindowClassName = "UnityWndClass";

        /// <summary>Optional log sink; the Unity host passes Debug.Log.</summary>
        public Action<string> Log;

        public int EffectiveWidthDip
        {
            get { return WindowWidthDip > 0 ? WindowWidthDip : WindowSizeDip; }
        }

        public int EffectiveHeightDip
        {
            get { return WindowHeightDip > 0 ? WindowHeightDip : WindowSizeDip; }
        }

        public void Validate()
        {
            if (WindowSizeDip < 64) WindowSizeDip = 64;
            if (WindowWidthDip <= 0) WindowWidthDip = WindowSizeDip;
            if (WindowHeightDip <= 0) WindowHeightDip = WindowSizeDip;
            if (WindowWidthDip < 64) WindowWidthDip = 64;
            if (WindowHeightDip < 64) WindowHeightDip = 64;
            if (PetBottomOffsetDip < 0) PetBottomOffsetDip = 0;
            if (InitialMarginDip < 0) InitialMarginDip = 0;
            if (HitRadiusRatio < 0.05f) HitRadiusRatio = 0.05f;
            if (HitRadiusRatio > 0.5f) HitRadiusRatio = 0.5f;
            if (AttachToleranceDip < 0) AttachToleranceDip = 0;
            if (ClickMaxMoveDip < 1f) ClickMaxMoveDip = 1f;
            if (ClickMaxMilliseconds < 50) ClickMaxMilliseconds = 50;
            if (FallDurationSeconds < 0.1f) FallDurationSeconds = 0.1f;
            if (FallDurationSeconds > 2f) FallDurationSeconds = 2f;
            if (TargetMinWidthDip < 1) TargetMinWidthDip = 1;
            if (TargetMinHeightDip < 1) TargetMinHeightDip = 1;
            if (string.IsNullOrEmpty(WindowClassName)) WindowClassName = "UnityWndClass";
        }
    }
}
