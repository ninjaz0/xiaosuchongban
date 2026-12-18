using System;

namespace Xiaosu.Avatar
{
    public struct AvatarGazeAngles
    {
        public float YawDeg;
        public float PitchDeg;
    }

    /// <summary>Pure helpers for the pointer gaze micro-follow (no UnityEngine types).</summary>
    public static class AvatarGazeMath
    {
        /// <summary>
        /// Maps a normalized pointer target in [-1, 1] to clamped yaw/pitch degrees.
        /// x &gt; 0 means the pointer is to the right; y &gt; 0 means above the avatar.
        /// </summary>
        public static AvatarGazeAngles ComputeTarget(
            float normalizedX,
            float normalizedY,
            float maxYawDeg,
            float maxPitchDeg)
        {
            float x = Clamp(normalizedX, -1f, 1f);
            float y = Clamp(normalizedY, -1f, 1f);
            if (maxYawDeg < 0f) maxYawDeg = 0f;
            if (maxPitchDeg < 0f) maxPitchDeg = 0f;

            return new AvatarGazeAngles
            {
                YawDeg = x * maxYawDeg,
                PitchDeg = y * maxPitchDeg
            };
        }

        public static AvatarGazeAngles MoveTowards(
            AvatarGazeAngles current,
            AvatarGazeAngles target,
            float maxDegreesPerSecond,
            float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            if (maxDegreesPerSecond < 0f) maxDegreesPerSecond = 0f;
            float maxStep = maxDegreesPerSecond * deltaTime;

            return new AvatarGazeAngles
            {
                YawDeg = Move(current.YawDeg, target.YawDeg, maxStep),
                PitchDeg = Move(current.PitchDeg, target.PitchDeg, maxStep)
            };
        }

        private static float Move(float current, float target, float maxDelta)
        {
            float delta = target - current;
            if (Math.Abs(delta) <= maxDelta) return target;
            return current + Math.Sign(delta) * maxDelta;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value)) return 0f;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
