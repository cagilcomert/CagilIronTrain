using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public enum WorldEventKind { SaltStorm, BanditWarning, BanditWave, VipArrival, MarketBoom, Telegraph }

    public sealed class ScheduledEvent
    {
        public int Id;
        public WorldEventKind Kind;
        public double Time;
        public int Payload;
    }

    /// <summary>
    /// Scheduled world events on a min-heap keyed by time. Same time = scheduling order.
    /// Schedule O(log n), Reschedule O(log n), TryPopDue O(log n).
    /// </summary>
    public sealed class EventScheduler
    {
        private readonly MinHeap<ScheduledEvent, double> _heap;

        public EventScheduler(int capacity = 32) { _heap = new MinHeap<ScheduledEvent, double>(capacity); }

        public int Count => _heap.Count;

        public void Schedule(ScheduledEvent e) => _heap.Push(e, e.Time);

        public bool Reschedule(ScheduledEvent e, double newTime)
        {
            if (!_heap.TryUpdatePriority(e, newTime)) return false;
            e.Time = newTime;
            return true;
        }

        public bool Cancel(ScheduledEvent e) => _heap.Remove(e);

        /// <summary>Call in a loop each tick until it returns false.</summary>
        public bool TryPopDue(double now, out ScheduledEvent e)
        {
            if (_heap.Count > 0 && _heap.PeekPriority() <= now)
            {
                e = _heap.Pop();
                return true;
            }
            e = null;
            return false;
        }

        public void Clear() => _heap.Clear();
    }
}
