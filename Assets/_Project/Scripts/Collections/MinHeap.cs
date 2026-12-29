using System;
using System.Collections.Generic;

namespace IronCaravan.Collections
{
    /// <summary>
    /// Binary min-heap priority queue with decrease-key. Equal priorities pop in arrival order.
    /// Items must be unique (a position index maps item to slot).
    /// Big-O: Push O(log n), Pop O(log n), Peek O(1), TryUpdatePriority O(log n), Contains O(1).
    /// </summary>
    public sealed class MinHeap<TItem, TPriority>
    {
        private struct Entry
        {
            public TItem Item;
            public TPriority Priority;
            public long Order;
        }

        private Entry[] _heap;
        private int _count;
        private long _nextOrder;
        private readonly Dictionary<TItem, int> _index;
        private readonly IComparer<TPriority> _comparer;

        public MinHeap(int capacity = 16, IComparer<TPriority> comparer = null, IEqualityComparer<TItem> itemComparer = null)
        {
            if (capacity < 1) capacity = 1;
            _heap = new Entry[capacity];
            _index = new Dictionary<TItem, int>(capacity, itemComparer ?? EqualityComparer<TItem>.Default);
            _comparer = comparer ?? Comparer<TPriority>.Default;
        }

        public int Count => _count;
        public bool Contains(TItem item) => _index.ContainsKey(item);

        public void Push(TItem item, TPriority priority)
        {
            if (_index.ContainsKey(item))
                throw new InvalidOperationException("Item already in heap; use TryUpdatePriority.");
            if (_count == _heap.Length) Array.Resize(ref _heap, _heap.Length * 2);

            _heap[_count] = new Entry { Item = item, Priority = priority, Order = _nextOrder++ };
            _index[item] = _count;
            SiftUp(_count++);
        }

        public TItem Pop()
        {
            if (_count == 0) throw new InvalidOperationException("Heap is empty.");
            TItem top = _heap[0].Item;
            RemoveAt(0);
            return top;
        }

        public bool TryPop(out TItem item, out TPriority priority)
        {
            if (_count == 0) { item = default; priority = default; return false; }
            item = _heap[0].Item;
            priority = _heap[0].Priority;
            RemoveAt(0);
            return true;
        }

        public TItem Peek()
        {
            if (_count == 0) throw new InvalidOperationException("Heap is empty.");
            return _heap[0].Item;
        }

        /// <summary>Item in internal heap slot <paramref name="index"/>: slot 0 is the minimum, the rest are NOT sorted. O(1).</summary>
        public TItem ItemAt(int index)
        {
            if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
            return _heap[index].Item;
        }

        public TPriority PeekPriority()
        {
            if (_count == 0) throw new InvalidOperationException("Heap is empty.");
            return _heap[0].Priority;
        }

        /// <summary>Changes the priority of an item already in the heap (up or down). False if absent.</summary>
        public bool TryUpdatePriority(TItem item, TPriority priority)
        {
            if (!_index.TryGetValue(item, out int i)) return false;
            _heap[i].Priority = priority;
            SiftUp(i);
            SiftDown(_index[item]);
            return true;
        }

        public bool Remove(TItem item)
        {
            if (!_index.TryGetValue(item, out int i)) return false;
            RemoveAt(i);
            return true;
        }

        public void Clear()
        {
            Array.Clear(_heap, 0, _count);
            _index.Clear();
            _count = 0;
            _nextOrder = 0;
        }

        private void RemoveAt(int i)
        {
            _index.Remove(_heap[i].Item);
            _count--;
            if (i != _count)
            {
                _heap[i] = _heap[_count];
                _index[_heap[i].Item] = i;
                _heap[_count] = default;
                TItem moved = _heap[i].Item;
                SiftUp(i);
                SiftDown(_index[moved]);
            }
            else
            {
                _heap[_count] = default;
            }
        }

        private bool Less(int a, int b)
        {
            int c = _comparer.Compare(_heap[a].Priority, _heap[b].Priority);
            return c != 0 ? c < 0 : _heap[a].Order < _heap[b].Order;
        }

        private void SiftUp(int i)
        {
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (!Less(i, parent)) break;
                Swap(i, parent);
                i = parent;
            }
        }

        private void SiftDown(int i)
        {
            while (true)
            {
                int left = 2 * i + 1;
                if (left >= _count) break;
                int smallest = left;
                int right = left + 1;
                if (right < _count && Less(right, left)) smallest = right;
                if (!Less(smallest, i)) break;
                Swap(i, smallest);
                i = smallest;
            }
        }

        private void Swap(int a, int b)
        {
            (_heap[a], _heap[b]) = (_heap[b], _heap[a]);
            _index[_heap[a].Item] = a;
            _index[_heap[b].Item] = b;
        }
    }
}
