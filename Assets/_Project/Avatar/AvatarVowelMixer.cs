using System;

namespace Xiaosu.Avatar
{
    /// <summary>
    /// Tracks the five vowel mouth weights (A/I/U/E/O) and maps them to VRM 1.0 preset
    /// expression names. The adapter feeds these weights into the model each frame.
    /// </summary>
    public sealed class AvatarVowelMixer
    {
        private const int VowelCount = 5;
        private readonly float[] _weights = new float[VowelCount];

        public void SetWeight(AvatarVowel vowel, float weight)
        {
            int index = (int)vowel;
            if (index < 0 || index >= VowelCount) return;
            _weights[index] = Clamp01(weight);
        }

        public float GetWeight(AvatarVowel vowel)
        {
            int index = (int)vowel;
            if (index < 0 || index >= VowelCount) return 0f;
            return _weights[index];
        }

        public void Reset()
        {
            for (int i = 0; i < VowelCount; i++) _weights[i] = 0f;
        }

        public bool HasActiveVowel
        {
            get
            {
                for (int i = 0; i < VowelCount; i++)
                {
                    if (_weights[i] > 0.001f) return true;
                }
                return false;
            }
        }

        public AvatarVowel DominantVowel
        {
            get
            {
                int best = 0;
                float bestWeight = -1f;
                for (int i = 0; i < VowelCount; i++)
                {
                    if (_weights[i] > bestWeight)
                    {
                        bestWeight = _weights[i];
                        best = i;
                    }
                }
                return (AvatarVowel)best;
            }
        }

        /// <summary>VRM 1.0 preset expression name for the vowel.</summary>
        public static string ExpressionPresetName(AvatarVowel vowel)
        {
            switch (vowel)
            {
                case AvatarVowel.A: return "aa";
                case AvatarVowel.I: return "ih";
                case AvatarVowel.U: return "ou";
                case AvatarVowel.E: return "ee";
                case AvatarVowel.O: return "oh";
                default: return "aa";
            }
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
