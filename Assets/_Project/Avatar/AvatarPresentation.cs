using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Xiaosu.Avatar
{
    /// <summary>Visual stage of the desktop avatar: egg before hatching, reveal transition, character.</summary>
    public enum AvatarStage
    {
        Egg = 0,
        Hatching = 1,
        Character = 2
    }

    public enum AvatarLoadStatus
    {
        Unloaded = 0,
        Loading = 1,
        Ready = 2,
        Failed = 3,
        Cancelled = 4
    }

    public enum AvatarVowel
    {
        A = 0,
        I = 1,
        U = 2,
        E = 3,
        O = 4
    }

    /// <summary>
    /// Extended avatar contract for the M1 desktop companion (FUMI-46): egg/hatch stage,
    /// gaze micro-follow, normalized hit testing, five-vowel mouth shapes and a per-frame tick.
    /// Pure C# (no UnityEngine) so the state logic stays unit-testable.
    /// </summary>
    public interface IAvatarPresentation : IAvatarAdapter
    {
        AvatarStage Stage { get; }

        AvatarLoadStatus LoadStatus { get; }

        string LastError { get; }

        IReadOnlyList<string> Expressions { get; }

        IReadOnlyList<string> Actions { get; }

        event Action<AvatarStage> StageChanged;

        /// <summary>
        /// Egg -> Hatching -> Character. Cancelling the token while hatching leaves the egg visible again.
        /// </summary>
        Task HatchAsync(CancellationToken cancellationToken);

        /// <summary>Return to the egg form (e.g. "restart from the egg").</summary>
        void ShowEgg();

        /// <summary>
        /// Pointer target in [-1, 1] normalized client coordinates (x right, y up).
        /// Out-of-range values are clamped.
        /// </summary>
        void SetGazeTarget(float normalizedX, float normalizedY);

        void ClearGaze();

        /// <summary>
        /// Normalized client-space hit test. x = 0 left .. 1 right, y = 0 top .. 1 bottom
        /// (same orientation as the Windows client rectangle).
        /// </summary>
        bool ContainsNormalizedPoint(float normalizedX, float normalizedY);

        /// <summary>Set one vowel mouth shape weight in [0, 1]; used by future lip sync.</summary>
        void SetVowel(AvatarVowel vowel, float weight);

        void ResetMouth();

        /// <summary>Advance idle/action/egg/gaze animation by deltaTime seconds.</summary>
        void Tick(float deltaTime);

        /// <summary>Pause or resume autonomous quiet actions (one-key pause, M1/FUMI-50).</summary>
        void SetPaused(bool paused);
    }
}
