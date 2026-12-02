using System;
using System.Collections.Concurrent;
using UnityEngine;
using Xiaosu.Core.Companion;

namespace Xiaosu.Bootstrap.Desktop
{
    /// <summary>Queues service callbacks and runs them on the Unity main thread.</summary>
    public sealed class MainThreadDispatcher : ICompanionDispatcher
    {
        private readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();

        public void Post(Action action)
        {
            if (action != null) queue.Enqueue(action);
        }

        public void Drain(int budget = 256)
        {
            while (budget-- > 0 && queue.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
        }
    }

    public sealed class SystemClock : ICompanionClock
    {
        public DateTimeOffset Now => DateTimeOffset.Now;
    }

    /// <summary>Tiny synthesized sound cues so mute has an audible effect. No audio files are bundled.</summary>
    public sealed class CompanionSounds
    {
        private readonly AudioSource source;
        private readonly AudioClip chirp, pop, chime;

        public CompanionSounds(GameObject host)
        {
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0.35f;
            chirp = Sweep("chirp", 0.12f, 880f, 1320f);
            pop = Sweep("pop", 0.18f, 520f, 1560f);
            chime = Sweep("chime", 0.35f, 1046f, 1046f, harmonic: 1568f);
        }

        public bool Muted { get; set; }

        public void Chirp() => Play(chirp);
        public void Pop() => Play(pop);
        public void Chime() => Play(chime);

        private void Play(AudioClip clip)
        {
            if (Muted || clip == null) return;
            source.PlayOneShot(clip);
        }

        private static AudioClip Sweep(string name, float seconds, float from, float to, float harmonic = 0f)
        {
            const int rate = 44100;
            var count = Mathf.CeilToInt(seconds * rate);
            var data = new float[count];
            var phase = 0.0;
            var phase2 = 0.0;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)count;
                var frequency = Mathf.Lerp(from, to, t);
                phase += 2.0 * Math.PI * frequency / rate;
                phase2 += 2.0 * Math.PI * harmonic / rate;
                var envelope = Mathf.Min(1f, t * 25f) * Mathf.Pow(1f - t, 2.2f);
                var sample = Math.Sin(phase) + (harmonic > 0f ? 0.4 * Math.Sin(phase2) : 0.0);
                data[i] = (float)(sample * envelope * 0.6);
            }
            var clip = AudioClip.Create(name, count, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
