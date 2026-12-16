using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public sealed class Passenger
    {
        public int Id;
        public int OriginStation;
        public int DestinationStation;
        public bool IsVip;
        public int VipRank;          // lower = boards earlier (governor = 0)
        public float Patience = float.PositiveInfinity; // seconds left before leaving the line
        public bool Cancelled;
    }

    /// <summary>
    /// Platform line. Regular passengers: RingQueue (first come, first served).
    /// VIPs jump the line through a MinHeap. Passengers whose patience runs out get a cancel flag;
    /// boarding skips them (lazy removal, no O(n) delete from the middle).
    /// </summary>
    public sealed class PlatformQueue
    {
        private readonly RingQueue<Passenger> _line;
        private readonly MinHeap<Passenger, int> _vip;

        public PlatformQueue(int capacity = 32)
        {
            _line = new RingQueue<Passenger>(capacity);
            _vip = new MinHeap<Passenger, int>(8);
        }

        /// <summary>Includes cancelled passengers not yet skipped.</summary>
        public int Waiting => _line.Count + _vip.Count;

        public void Arrive(Passenger passenger)
        {
            if (passenger.IsVip) _vip.Push(passenger, passenger.VipRank);
            else _line.Enqueue(passenger);
        }

        /// <summary>O(n) over the line, zero allocation.</summary>
        public void Tick(float deltaTime)
        {
            for (int i = 0; i < _line.Count; i++)
            {
                var p = _line[i];
                if (p.Cancelled) continue;
                p.Patience -= deltaTime;
                if (p.Patience <= 0f) p.Cancelled = true;
            }

            // Passengers who gave up at the front of the line can leave now, O(1) each.
            while (_line.TryPeek(out var front) && front.Cancelled) _line.Dequeue();
        }

        /// <summary>Passengers still willing to board. O(n): call on UI refresh, not every frame.</summary>
        public int CountActive()
        {
            int active = _vip.Count;
            for (int i = 0; i < _line.Count; i++)
                if (!_line[i].Cancelled) active++;
            return active;
        }

        public void Clear()
        {
            _line.Clear();
            _vip.Clear();
        }

        public bool TryBoard(out Passenger passenger)
        {
            if (_vip.Count > 0) { passenger = _vip.Pop(); return true; }
            while (_line.TryDequeue(out passenger))
                if (!passenger.Cancelled) return true;
            passenger = null;
            return false;
        }
    }
}
