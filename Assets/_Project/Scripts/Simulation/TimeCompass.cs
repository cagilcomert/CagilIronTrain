using System;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    /// <summary>One physics-tick snapshot. Plain struct: zero GC.</summary>
    public struct TrainSnapshot
    {
        public float Time;
        public float Distance;
        public float Speed;
        public int WagonCount;
    }

    /// <summary>
    /// Rewinds the last N seconds. 50 Hz x 10 s = 500 records in a fixed ring buffer.
    /// Record O(1) (overwrites oldest), TryRewind O(1) (takes newest).
    /// </summary>
    public sealed class TimeCompass
    {
        private readonly RingBuffer<TrainSnapshot> _buffer;

        public TimeCompass(float seconds = 10f, int hz = 50)
        {
            _buffer = new RingBuffer<TrainSnapshot>(Math.Max(1, (int)Math.Ceiling(seconds * hz)));
        }

        public int Count => _buffer.Count;
        public int Capacity => _buffer.Capacity;

        public void Record(in TrainSnapshot snapshot) => _buffer.PushBack(snapshot);
        public bool TryRewind(out TrainSnapshot snapshot) => _buffer.TryPopBack(out snapshot);
        public void Clear() => _buffer.Clear();
    }
}
