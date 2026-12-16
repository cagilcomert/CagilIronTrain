using System;

namespace IronCaravan.Collections
{
    /// <summary>
    /// Array-backed LIFO stack. Used by TrackEditHistory, UIScreenStack and ObjectPool.
    /// Big-O: Push amortized O(1) (O(n) on grow), Pop/Peek O(1), Clear O(n).
    /// </summary>
    public sealed class ArrayStack<T>
    {
        private T[] _items;
        private int _count;

        public ArrayStack(int capacity = 16)
        {
            _items = new T[capacity < 1 ? 1 : capacity];
        }

        public int Count => _count;
        public int Capacity => _items.Length;
        public bool IsEmpty => _count == 0;

        public void Push(T item)
        {
            if (_count == _items.Length) Grow();
            _items[_count++] = item;
        }

        public T Pop()
        {
            if (_count == 0) throw new InvalidOperationException("Stack is empty.");
            T item = _items[--_count];
            _items[_count] = default; // release reference
            return item;
        }

        public bool TryPop(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = _items[--_count];
            _items[_count] = default;
            return true;
        }

        public T Peek()
        {
            if (_count == 0) throw new InvalidOperationException("Stack is empty.");
            return _items[_count - 1];
        }

        public bool TryPeek(out T item)
        {
            if (_count == 0) { item = default; return false; }
            item = _items[_count - 1];
            return true;
        }

        public void Clear()
        {
            Array.Clear(_items, 0, _count);
            _count = 0;
        }

        private void Grow()
        {
            var bigger = new T[_items.Length * 2];
            Array.Copy(_items, bigger, _count);
            _items = bigger;
        }
    }
}
