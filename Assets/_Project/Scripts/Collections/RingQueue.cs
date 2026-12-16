using System;

namespace IronCaravan.Collections
{
    /// <summary>
    /// FIFO queue on a circular buffer (head/tail indices that wrap). Grows 2x when full.
    /// Used by the platform line, telegraph, bandit waves and BFS routing.
    /// Big-O: Enqueue amortized O(1), Dequeue/Peek O(1), indexer O(1).
    /// </summary>
    public sealed class RingQueue<T>
    {
        private T[] _buffer;
        private int _head;
        private int _tail;
        private int _count;

        public RingQueue(int capacity = 16)
        {
            _buffer = new T[capacity < 1 ? 1 : capacity];
        }

        public int Count => _count;
        public int Capacity => _buffer.Length;
        public bool IsEmpty => _count == 0;

        /// <summary>Element at position <paramref name="index"/> counted from the front (0 = next to dequeue).</summary>
        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
                return _buffer[(_head + index) % _buffer.Length];
            }
        }

        public void Enqueue(T item)
        {
            if (_count == _buffer.Length) Grow(); // 2x
            _buffer[_tail] = item;
            _tail = (_tail + 1) % _buffer.Length; // wrap
            _count++;
        }

        public T Dequeue()
        {
            if (_count == 0) throw new InvalidOperationException("Queue is empty.");
            T item = _buffer[_head];
            _buffer[_head] = default; // release reference
            _head = (_head + 1) % _buffer.Length;
            _count--;
            return item;
        }

        public bool TryDequeue(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = Dequeue();
            return true;
        }

        public T Peek()
        {
            if (_count == 0) throw new InvalidOperationException("Queue is empty.");
            return _buffer[_head];
        }

        public bool TryPeek(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = _buffer[_head];
            return true;
        }

        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = _tail = _count = 0;
        }

        private void Grow()
        {
            var bigger = new T[_buffer.Length * 2];
            for (int i = 0; i < _count; i++)
                bigger[i] = _buffer[(_head + i) % _buffer.Length]; // unwrap in order
            _buffer = bigger;
            _head = 0;
            _tail = _count;
        }
    }
}
