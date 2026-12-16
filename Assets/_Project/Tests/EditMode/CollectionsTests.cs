using System.Collections.Generic;
using IronCaravan.Collections;
using NUnit.Framework;

namespace IronCaravan.Tests
{
    public class ArrayStackTests
    {
        [Test]
        public void PushPop_IsLifo_AndGrows()
        {
            var s = new ArrayStack<int>(2);
            for (int i = 1; i <= 5; i++) s.Push(i);
            Assert.AreEqual(5, s.Count);
            for (int i = 5; i >= 1; i--) Assert.AreEqual(i, s.Pop());
            Assert.IsTrue(s.IsEmpty);
            Assert.IsFalse(s.TryPop(out _));
        }
    }

    public class RingQueueTests
    {
        [Test]
        public void Enqueue_AfterWrap_GrowKeepsOrder()
        {
            var q = new RingQueue<int>(4);
            q.Enqueue(1); q.Enqueue(2); q.Enqueue(3); q.Enqueue(4);
            q.Dequeue(); q.Dequeue();          // head moves to index 2
            q.Enqueue(5); q.Enqueue(6);        // wraps around
            q.Enqueue(7);                      // forces Grow while wrapped
            int[] expected = { 3, 4, 5, 6, 7 };
            foreach (int e in expected) Assert.AreEqual(e, q.Dequeue());
            Assert.AreEqual(0, q.Count);
        }
    }

    public class RingBufferTests
    {
        [Test]
        public void PushBack_WhenFull_DropsOldest()
        {
            var b = new RingBuffer<int>(3);
            for (int i = 1; i <= 5; i++) b.PushBack(i);
            Assert.IsTrue(b.IsFull);
            Assert.AreEqual(3, b[0]);
            Assert.IsTrue(b.TryPopBack(out int last)); Assert.AreEqual(5, last);
            Assert.IsTrue(b.TryPopFront(out int first)); Assert.AreEqual(3, first);
            Assert.AreEqual(1, b.Count);
        }
    }

    public class DoublyLinkedListTests
    {
        private static List<int> ToList(DoublyLinkedList<int> l)
        {
            var r = new List<int>();
            foreach (int v in l) r.Add(v);
            return r;
        }

        [Test]
        public void SplitAfter_ThenConcat_RestoresChain()
        {
            var l = new DoublyLinkedList<int>();
            var n1 = l.AddLast(1); l.AddLast(2); l.AddLast(3); l.AddLast(4);
            var tail = l.SplitAfter(n1);
            CollectionAssert.AreEqual(new[] { 1 }, ToList(l));
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, ToList(tail));
            l.Concat(tail);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, ToList(l));
            Assert.AreEqual(4, l.Count);
            Assert.AreEqual(0, tail.Count);
        }

        [Test]
        public void Reverse_And_MergeSort()
        {
            var l = new DoublyLinkedList<int>();
            foreach (int v in new[] { 5, 1, 4, 2, 3 }) l.AddLast(v);
            l.Reverse();
            CollectionAssert.AreEqual(new[] { 3, 2, 4, 1, 5 }, ToList(l));
            l.MergeSort(Comparer<int>.Default);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, ToList(l));
            Assert.AreEqual(1, l.Head.Value);
            Assert.AreEqual(5, l.Tail.Value);
            Assert.IsNull(l.Head.Prev);
        }

        [Test]
        public void Remove_Middle_RelinksNeighbours()
        {
            var l = new DoublyLinkedList<int>();
            l.AddLast(1); var mid = l.AddLast(2); l.AddLast(3);
            l.Remove(mid);
            CollectionAssert.AreEqual(new[] { 1, 3 }, ToList(l));
            Assert.AreSame(l.Head, l.Tail.Prev);
        }
    }

    public class MinHeapTests
    {
        [Test]
        public void Pop_ReturnsByPriority_ThenArrival()
        {
            var h = new MinHeap<string, int>();
            h.Push("c", 3); h.Push("a", 1); h.Push("b1", 2); h.Push("b2", 2);
            Assert.AreEqual("a", h.Pop());
            Assert.AreEqual("b1", h.Pop());
            Assert.AreEqual("b2", h.Pop());
            Assert.AreEqual("c", h.Pop());
        }

        [Test]
        public void UpdateAndRemove_KeepHeapValid()
        {
            var h = new MinHeap<int, float>();
            for (int i = 0; i < 20; i++) h.Push(i, 100 - i);
            Assert.IsTrue(h.TryUpdatePriority(0, -1f));
            Assert.IsTrue(h.Remove(19));
            Assert.AreEqual(0, h.Pop());
            float last = float.MinValue;
            while (h.TryPop(out _, out float p)) { Assert.GreaterOrEqual(p, last); last = p; }
        }
    }

    public class SortingTests
    {
        private static int[] Random(int n, int seed)
        {
            var r = new System.Random(seed);
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = r.Next(1000);
            return a;
        }

        private static void AssertSorted(int[] a)
        {
            for (int i = 1; i < a.Length; i++) Assert.LessOrEqual(a[i - 1], a[i]);
        }

        [Test] public void Insertion() { var a = Random(50, 1); Sorting.InsertionSort(a, a.Length, Comparer<int>.Default); AssertSorted(a); }
        [Test] public void Merge() { var a = Random(500, 2); Sorting.MergeSort(a, a.Length, Comparer<int>.Default); AssertSorted(a); }
        [Test] public void Quick() { var a = Random(500, 3); Sorting.QuickSort(a, a.Length, Comparer<int>.Default); AssertSorted(a); }

        [Test]
        public void TopK_ReturnsGreatestFirst()
        {
            int[] a = { 5, 9, 1, 7, 3, 8 };
            var result = new int[3];
            int n = Sorting.TopK(a, a.Length, 3, Comparer<int>.Default, result);
            Assert.AreEqual(3, n);
            CollectionAssert.AreEqual(new[] { 9, 8, 7 }, result);
        }
    }
}
