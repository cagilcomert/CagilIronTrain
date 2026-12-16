using System;
using System.Collections.Generic;

namespace IronCaravan.Collections
{
    public sealed class DLNode<T>
    {
        /// <summary>Public field so struct payloads can be edited in place: node.Value.Distance = x.</summary>
        public T Value;
        public DLNode<T> Prev { get; internal set; }
        public DLNode<T> Next { get; internal set; }
        public DoublyLinkedList<T> List { get; internal set; }

        internal DLNode(T value) { Value = value; }
    }

    /// <summary>
    /// Doubly linked list behind TrainChain. Breakaway = SplitAfter, recoupling = Concat, turntable = Reverse.
    /// Big-O: AddFirst/AddLast/InsertAfter/InsertBefore/Remove O(1);
    /// SplitAfter O(k) and Concat O(m) (owner pointers are re-assigned); Reverse O(n); MergeSort O(n log n), stable, no copying.
    /// </summary>
    public sealed class DoublyLinkedList<T>
    {
        private DLNode<T> _head;
        private DLNode<T> _tail;
        private int _count;

        public DLNode<T> Head => _head;
        public DLNode<T> Tail => _tail;
        public int Count => _count;

        public DLNode<T> AddFirst(T value)
        {
            var node = new DLNode<T>(value) { List = this, Next = _head };
            if (_head != null) _head.Prev = node; else _tail = node;
            _head = node;
            _count++;
            return node;
        }

        public DLNode<T> AddLast(T value)
        {
            var node = new DLNode<T>(value) { List = this, Prev = _tail };
            if (_tail != null) _tail.Next = node; else _head = node;
            _tail = node;
            _count++;
            return node;
        }

        public DLNode<T> InsertAfter(DLNode<T> node, T value)
        {
            Validate(node);
            var created = new DLNode<T>(value) { List = this, Prev = node, Next = node.Next };
            if (node.Next != null) node.Next.Prev = created; else _tail = created;
            node.Next = created;
            _count++;
            return created;
        }

        public DLNode<T> InsertBefore(DLNode<T> node, T value)
        {
            Validate(node);
            if (node.Prev == null) return AddFirst(value);
            return InsertAfter(node.Prev, value);
        }

        public void Remove(DLNode<T> node)
        {
            Validate(node);
            if (node.Prev != null) node.Prev.Next = node.Next; else _head = node.Next;
            if (node.Next != null) node.Next.Prev = node.Prev; else _tail = node.Prev;
            node.Prev = node.Next = null;
            node.List = null;
            _count--;
        }

        /// <summary>Cuts the chain after <paramref name="node"/>; returns everything behind it as a new list.</summary>
        public DoublyLinkedList<T> SplitAfter(DLNode<T> node)
        {
            Validate(node);
            var rest = new DoublyLinkedList<T>();
            var first = node.Next;
            if (first == null) return rest;

            node.Next = null;
            first.Prev = null;
            rest._head = first;
            rest._tail = _tail;
            _tail = node;

            int moved = 0;
            for (var n = first; n != null; n = n.Next) { n.List = rest; moved++; }
            rest._count = moved;
            _count -= moved;
            return rest;
        }

        /// <summary>Appends all nodes of <paramref name="other"/> to the end; <paramref name="other"/> becomes empty.</summary>
        public void Concat(DoublyLinkedList<T> other)
        {
            if (other == null || other._count == 0) return;
            if (ReferenceEquals(other, this)) throw new InvalidOperationException("Cannot concat a list with itself.");

            for (var n = other._head; n != null; n = n.Next) n.List = this;
            if (_tail != null) { _tail.Next = other._head; other._head.Prev = _tail; }
            else _head = other._head;
            _tail = other._tail;
            _count += other._count;

            other._head = other._tail = null;
            other._count = 0;
        }

        /// <summary>Turntable: the whole chain is reversed in place.</summary>
        public void Reverse()
        {
            var n = _head;
            while (n != null)
            {
                var next = n.Next;
                n.Next = n.Prev;
                n.Prev = next;
                n = next;
            }
            var oldHead = _head;
            _head = _tail;
            _tail = oldHead;
        }

        public void Clear()
        {
            var n = _head;
            while (n != null)
            {
                var next = n.Next;
                n.Prev = n.Next = null;
                n.List = null;
                n = next;
            }
            _head = _tail = null;
            _count = 0;
        }

        /// <summary>Stable merge sort that relinks nodes instead of copying values (shunting yard Auto-Arrange).</summary>
        public void MergeSort(IComparer<T> comparer)
        {
            if (_count < 2) return;
            _head = MergeSortChain(_head, comparer);

            DLNode<T> prev = null;
            for (var n = _head; n != null; n = n.Next) { n.Prev = prev; prev = n; }
            _tail = prev;
        }

        public Enumerator GetEnumerator() => new Enumerator(_head);

        public struct Enumerator
        {
            private DLNode<T> _next;
            private DLNode<T> _current;

            internal Enumerator(DLNode<T> head) { _next = head; _current = null; }

            public T Current => _current.Value;

            public bool MoveNext()
            {
                if (_next == null) return false;
                _current = _next;
                _next = _next.Next;
                return true;
            }
        }

        private void Validate(DLNode<T> node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (node.List != this) throw new InvalidOperationException("Node does not belong to this list.");
        }

        private static DLNode<T> MergeSortChain(DLNode<T> head, IComparer<T> comparer)
        {
            if (head == null || head.Next == null) return head;

            DLNode<T> slow = head, fast = head.Next;
            while (fast != null && fast.Next != null) { slow = slow.Next; fast = fast.Next.Next; }

            var right = slow.Next;
            slow.Next = null;
            return Merge(MergeSortChain(head, comparer), MergeSortChain(right, comparer), comparer);
        }

        private static DLNode<T> Merge(DLNode<T> a, DLNode<T> b, IComparer<T> comparer)
        {
            DLNode<T> head = null, tail = null;
            while (a != null && b != null)
            {
                DLNode<T> pick;
                if (comparer.Compare(b.Value, a.Value) < 0) { pick = b; b = b.Next; }
                else { pick = a; a = a.Next; } // ties keep left first: stable
                if (head == null) head = pick; else tail.Next = pick;
                tail = pick;
            }
            var rest = a ?? b;
            if (head == null) return rest;
            tail.Next = rest;
            return head;
        }
    }
}
