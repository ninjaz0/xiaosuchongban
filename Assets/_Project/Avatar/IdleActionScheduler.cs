using System;
using System.Collections.Generic;

namespace Xiaosu.Avatar
{
    /// <summary>
    /// Low-distraction scheduler for quiet self-directed actions ("安静共处"). Picks one
    /// quiet action id at random intervals; deterministic when seeded so tests stay stable.
    /// </summary>
    public sealed class IdleActionScheduler
    {
        private readonly IReadOnlyList<string> _actionIds;
        private readonly float _minIntervalSeconds;
        private readonly float _maxIntervalSeconds;
        private readonly Random _random;
        private float _remaining;
        private bool _paused;

        public IdleActionScheduler(
            IReadOnlyList<string> quietActionIds,
            float minIntervalSeconds,
            float maxIntervalSeconds,
            int seed)
        {
            _actionIds = quietActionIds ?? Array.Empty<string>();
            _minIntervalSeconds = minIntervalSeconds < 0f ? 0f : minIntervalSeconds;
            _maxIntervalSeconds = maxIntervalSeconds < _minIntervalSeconds
                ? _minIntervalSeconds
                : maxIntervalSeconds;
            _random = new Random(seed);
            _remaining = NextDelay();
        }

        public bool IsPaused
        {
            get { return _paused; }
        }

        public float TimeUntilNextAction
        {
            get { return _remaining; }
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
        }

        public void Reset()
        {
            _remaining = NextDelay();
        }

        /// <summary>Returns the next quiet action id when due, otherwise null.</summary>
        public string Tick(float deltaTime)
        {
            if (_paused || _actionIds.Count == 0) return null;
            if (deltaTime < 0f) deltaTime = 0f;

            _remaining -= deltaTime;
            if (_remaining > 0f) return null;

            _remaining = NextDelay();
            return _actionIds[_random.Next(_actionIds.Count)];
        }

        private float NextDelay()
        {
            double unit = _random.NextDouble();
            return _minIntervalSeconds + (float)unit * (_maxIntervalSeconds - _minIntervalSeconds);
        }
    }
}
