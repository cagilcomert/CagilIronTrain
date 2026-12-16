using System;

namespace IronCaravan.Collections
{
    /// <summary>
    /// Fixed-capacity ring buffer used as a deque. Recording overwrites the oldest entry
    /// (queue behaviour), rewinding takes the newest (stack behaviour). Never allocates after construction.
    /// Big-O: PushBack, TryPopBack, TryPopFront, indexer all O(1).
    /// </summary>
    public sealed class RingBuffer<T>
    {
        private readonly T[] _items;
        private int _start; // oldest
        private int _end;   // one past newest
        private int _count;

        public RingBuffer(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            _items = new T[capacity];
        }

        public int Count => _count;
        public int Capacity => _items.Length;
        public bool IsFull => _count == _items.Length;

        /// <summary>Element at <paramref name="index"/>, 0 = oldest.</summary>
        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
                return _items[(_start + index) % _items.Length];
            }
        }

        public void PushBack(in T item)
        {
            _items[_end] = item;
            _end = (_end + 1) % _items.Length;
            if (_count == _items.Length)
                _start = (_start + 1) % _items.Length; // drop oldest
            else
                _count++;
        }

        public bool TryPopBack(out T item)
        {
            if (_count == 0) { item = default; return false; }
            _end = (_end - 1 + _items.Length) % _items.Length;
            item = _items[_end];
            _items[_end] = default;
            _count--;
            return true;
        }

        public bool TryPopFront(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = _items[_start];
            _items[_start] = default;
            _start = (_start + 1) % _items.Length;
            _count--;
            return true;
        }

        public bool TryPeekBack(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = _items[(_end - 1 + _items.Length) % _items.Length];
            return true;
        }

        public void Clear()
        {
            Array.Clear(_items, 0, _items.Length);
            _start = _end = _count = 0;
        }
    }
}
