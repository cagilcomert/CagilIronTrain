using System;
using System.Collections.Generic;

namespace IronCaravan.Collections
{
    /// <summary>
    /// Hand-written sorting algorithms. All work on the first <c>count</c> slots of an array.
    /// InsertionSort: O(n^2), O(n) on nearly sorted data, stable, in place.
    /// MergeSort: O(n log n), stable, O(n) buffer (pass one in to avoid allocation).
    /// QuickSort: hybrid (median-of-three + insertion under 16), average O(n log n), in place, not stable.
    /// TopK: heap-based partial sort, O(n log k).
    /// </summary>
    public static class Sorting
    {
        private const int InsertionThreshold = 16;

        public static void InsertionSort<T>(T[] items, int count, IComparer<T> comparer)
        {
            CheckArgs(items, count, comparer);
            if (count > 1) InsertionSortRange(items, 0, count - 1, comparer);
        }

        public static void MergeSort<T>(T[] items, int count, IComparer<T> comparer, T[] buffer = null)
        {
            CheckArgs(items, count, comparer);
            if (count < 2) return;
            if (buffer == null || buffer.Length < count) buffer = new T[count];
            MergeSortRange(items, buffer, 0, count - 1, comparer);
        }

        public static void QuickSort<T>(T[] items, int count, IComparer<T> comparer)
        {
            CheckArgs(items, count, comparer);
            if (count > 1) QuickSortRange(items, 0, count - 1, comparer);
        }

        /// <summary>
        /// Writes the k greatest items (per comparer) into <paramref name="result"/>, greatest first.
        /// Returns how many were written (min(k, count)).
        /// </summary>
        public static int TopK<T>(T[] items, int count, int k, IComparer<T> comparer, T[] result)
        {
            CheckArgs(items, count, comparer);
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (k > result.Length) k = result.Length;
            if (k <= 0) return 0;

            // result[0..size) is a min-heap of the best k seen so far.
            int size = 0;
            for (int i = 0; i < count; i++)
            {
                if (size < k)
                {
                    result[size] = items[i];
                    HeapUp(result, size++, comparer);
                }
                else if (comparer.Compare(items[i], result[0]) > 0)
                {
                    result[0] = items[i];
                    HeapDown(result, 0, size, comparer);
                }
            }

            // Heap-sort extraction: min goes to the back, leaving the array in descending order.
            for (int end = size - 1; end > 0; end--)
            {
                Swap(result, 0, end);
                HeapDown(result, 0, end, comparer);
            }
            return size;
        }

        private static void InsertionSortRange<T>(T[] a, int lo, int hi, IComparer<T> c)
        {
            for (int i = lo + 1; i <= hi; i++)
            {
                T key = a[i];
                int j = i - 1;
                while (j >= lo && c.Compare(a[j], key) > 0)
                {
                    a[j + 1] = a[j];
                    j--;
                }
                a[j + 1] = key;
            }
        }

        private static void MergeSortRange<T>(T[] a, T[] tmp, int lo, int hi, IComparer<T> c)
        {
            if (hi - lo + 1 <= InsertionThreshold)
            {
                InsertionSortRange(a, lo, hi, c); // stable, so merge sort stays stable
                return;
            }

            int mid = lo + ((hi - lo) >> 1);
            MergeSortRange(a, tmp, lo, mid, c);
            MergeSortRange(a, tmp, mid + 1, hi, c);
            if (c.Compare(a[mid], a[mid + 1]) <= 0) return; // already in order

            Array.Copy(a, lo, tmp, lo, hi - lo + 1);
            int i = lo, j = mid + 1, k = lo;
            while (i <= mid && j <= hi)
                a[k++] = c.Compare(tmp[j], tmp[i]) < 0 ? tmp[j++] : tmp[i++];
            while (i <= mid) a[k++] = tmp[i++];
            while (j <= hi) a[k++] = tmp[j++];
        }

        private static void QuickSortRange<T>(T[] a, int lo, int hi, IComparer<T> c)
        {
            while (hi - lo + 1 > InsertionThreshold)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (c.Compare(a[mid], a[lo]) < 0) Swap(a, lo, mid);
                if (c.Compare(a[hi], a[lo]) < 0) Swap(a, lo, hi);
                if (c.Compare(a[hi], a[mid]) < 0) Swap(a, mid, hi);
                T pivot = a[mid];

                int i = lo, j = hi;
                while (i <= j)
                {
                    while (c.Compare(a[i], pivot) < 0) i++;
                    while (c.Compare(a[j], pivot) > 0) j--;
                    if (i <= j) { Swap(a, i, j); i++; j--; }
                }

                // Recurse into the smaller half, loop on the larger: O(log n) stack depth.
                if (j - lo < hi - i) { QuickSortRange(a, lo, j, c); lo = i; }
                else { QuickSortRange(a, i, hi, c); hi = j; }
            }
            InsertionSortRange(a, lo, hi, c);
        }

        private static void HeapUp<T>(T[] h, int i, IComparer<T> c)
        {
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (c.Compare(h[i], h[p]) >= 0) break;
                Swap(h, i, p);
                i = p;
            }
        }

        private static void HeapDown<T>(T[] h, int i, int size, IComparer<T> c)
        {
            while (true)
            {
                int l = 2 * i + 1;
                if (l >= size) break;
                int m = l;
                if (l + 1 < size && c.Compare(h[l + 1], h[l]) < 0) m = l + 1;
                if (c.Compare(h[m], h[i]) >= 0) break;
                Swap(h, i, m);
                i = m;
            }
        }

        private static void Swap<T>(T[] a, int i, int j)
        {
            T t = a[i];
            a[i] = a[j];
            a[j] = t;
        }

        private static void CheckArgs<T>(T[] items, int count, IComparer<T> comparer)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));
            if ((uint)count > (uint)items.Length) throw new ArgumentOutOfRangeException(nameof(count));
        }
    }

    /// <summary>Flips any comparer; used for descending sorts.</summary>
    public sealed class DescendingComparer<T> : IComparer<T>
    {
        private readonly IComparer<T> _inner;
        public DescendingComparer(IComparer<T> inner) { _inner = inner ?? throw new ArgumentNullException(nameof(inner)); }
        public int Compare(T x, T y) => _inner.Compare(y, x);
    }
}
