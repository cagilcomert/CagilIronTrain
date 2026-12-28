using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Tiny procedural sound bank: no audio files needed. Clips are generated once and cached.</summary>
    public static class SoundKit
    {
        private const int Rate = 44100;
        private static AudioClip _chuff, _click, _coin, _alarm, _whistle, _clank;

        public static AudioClip Chuff => _chuff ??= Make("chuff", 0.18f, (t, n) => Noise() * Mathf.Exp(-t * 26f) * 0.8f);
        public static AudioClip Click => _click ??= Make("click", 0.05f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * 1400f) * Mathf.Exp(-t * 90f) * 0.5f);

        public static AudioClip Coin => _coin ??= Make("coin", 0.32f, (t, n) =>
        {
            float f = t < 0.08f ? 988f : 1319f;
            return Mathf.Sin(t * 2f * Mathf.PI * f) * Mathf.Exp(-t * 9f) * 0.45f;
        });

        public static AudioClip Alarm => _alarm ??= Make("alarm", 0.9f, (t, n) =>
        {
            float gate = (int)(t * 6f) % 2 == 0 ? 1f : 0f;
            return Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 520f)) * gate * 0.18f * (1f - t / 0.9f);
        });

        public static AudioClip Clank => _clank ??= Make("clank", 0.5f, (t, n) =>
            (Mathf.Sin(t * 2f * Mathf.PI * 310f) + 0.7f * Mathf.Sin(t * 2f * Mathf.PI * 823f) + Noise() * 0.8f * Mathf.Exp(-t * 40f)) * Mathf.Exp(-t * 11f) * 0.4f);

        public static AudioClip Whistle => _whistle ??= Make("whistle", 1.1f, (t, n) =>
        {
            float env = Mathf.Clamp01(t * 12f) * Mathf.Clamp01((1.1f - t) * 5f);
            float s = Mathf.Sin(t * 2f * Mathf.PI * 587f) + 0.6f * Mathf.Sin(t * 2f * Mathf.PI * 740f) + 0.4f * Mathf.Sin(t * 2f * Mathf.PI * 880f);
            return (s * 0.18f + Noise() * 0.03f) * env;
        });

        private static uint _seed = 2463534242u;

        private static float Noise()
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return (_seed / (float)uint.MaxValue) * 2f - 1f;
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, int, float> wave)
        {
            int samples = Mathf.CeilToInt(seconds * Rate);
            var data = new float[samples];
            for (int i = 0; i < samples; i++) data[i] = wave(i / (float)Rate, i);
            var clip = AudioClip.Create(name, samples, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
