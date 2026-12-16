using System;
using System.Collections.Generic;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public struct CargoLot
    {
        public int CargoId;
        public string Name;
        public int Price;
        public float Weight;
        public int Rarity;

        public float ValuePerWeight => Weight <= 0f ? float.MaxValue : Price / Weight;
    }

    public enum MarketColumn { Price, Weight, Rarity, Name }

    /// <summary>
    /// Market table.
    /// Add: one insertion-sort step, O(n) worst, O(1) when already in place.
    /// SortBy: merge sort, stable, so clicking columns one after another keeps the previous order on ties.
    /// AutoLoad: descending value/weight merge sort + greedy, O(n log n).
    /// TopProfitable: heap partial sort, O(n log k).
    /// </summary>
    public sealed class MarketBoard
    {
        private static readonly IComparer<CargoLot> ByPrice = new PriceComparer();
        private static readonly IComparer<CargoLot> ByWeight = new WeightComparer();
        private static readonly IComparer<CargoLot> ByRarity = new RarityComparer();
        private static readonly IComparer<CargoLot> ByName = new NameComparer();
        private static readonly IComparer<CargoLot> ByRatioDescending = new DescendingComparer<CargoLot>(new RatioComparer());

        private CargoLot[] _lots;
        private CargoLot[] _buffer;
        private int _count;
        private IComparer<CargoLot> _order = ByPrice;

        public MarketBoard(int capacity = 32)
        {
            _lots = new CargoLot[Math.Max(1, capacity)];
            _buffer = new CargoLot[_lots.Length];
        }

        public int Count => _count;

        public CargoLot this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
                return _lots[index];
            }
        }

        /// <summary>Adds a lot and slides it into place under the current order (insertion step).</summary>
        public void Add(in CargoLot lot)
        {
            if (_count == _lots.Length)
            {
                Array.Resize(ref _lots, _lots.Length * 2);
                _buffer = new CargoLot[_lots.Length];
            }

            int j = _count - 1;
            while (j >= 0 && _order.Compare(_lots[j], lot) > 0)
            {
                _lots[j + 1] = _lots[j];
                j--;
            }
            _lots[j + 1] = lot;
            _count++;
        }

        public void SortBy(MarketColumn column, bool descending = false)
        {
            IComparer<CargoLot> c = Comparer(column);
            _order = descending ? new DescendingComparer<CargoLot>(c) : c;
            Sorting.MergeSort(_lots, _count, _order, _buffer);
        }

        /// <summary>Fills <paramref name="chosen"/> greedily by value/weight until <paramref name="capacityWeight"/> is reached.</summary>
        public int AutoLoad(float capacityWeight, CargoLot[] chosen)
        {
            Array.Copy(_lots, _buffer, _count);
            Sorting.MergeSort(_buffer, _count, ByRatioDescending);

            int picked = 0;
            float used = 0f;
            for (int i = 0; i < _count && picked < chosen.Length; i++)
            {
                if (used + _buffer[i].Weight > capacityWeight) continue;
                used += _buffer[i].Weight;
                chosen[picked++] = _buffer[i];
            }
            return picked;
        }

        /// <summary>The k most expensive lots, most expensive first.</summary>
        public int TopProfitable(int k, CargoLot[] result) => Sorting.TopK(_lots, _count, k, ByPrice, result);

        public void Clear()
        {
            Array.Clear(_lots, 0, _count);
            _count = 0;
        }

        private static IComparer<CargoLot> Comparer(MarketColumn column)
        {
            switch (column)
            {
                case MarketColumn.Weight: return ByWeight;
                case MarketColumn.Rarity: return ByRarity;
                case MarketColumn.Name: return ByName;
                default: return ByPrice;
            }
        }

        private sealed class PriceComparer : IComparer<CargoLot>
        {
            public int Compare(CargoLot x, CargoLot y) => x.Price.CompareTo(y.Price);
        }

        private sealed class WeightComparer : IComparer<CargoLot>
        {
            public int Compare(CargoLot x, CargoLot y) => x.Weight.CompareTo(y.Weight);
        }

        private sealed class RarityComparer : IComparer<CargoLot>
        {
            public int Compare(CargoLot x, CargoLot y) => x.Rarity.CompareTo(y.Rarity);
        }

        private sealed class NameComparer : IComparer<CargoLot>
        {
            public int Compare(CargoLot x, CargoLot y) => string.CompareOrdinal(x.Name, y.Name);
        }

        private sealed class RatioComparer : IComparer<CargoLot>
        {
            public int Compare(CargoLot x, CargoLot y) => x.ValuePerWeight.CompareTo(y.ValuePerWeight);
        }
    }

    public struct LeaderboardEntry
    {
        public string Name;
        public int Score;
    }

    /// <summary>10,000+ rows: hybrid quick sort, in place, average O(n log n).</summary>
    public sealed class Leaderboard
    {
        private static readonly IComparer<LeaderboardEntry> ByScoreDescending = new ScoreDescending();

        private LeaderboardEntry[] _entries;
        private int _count;

        public Leaderboard(int capacity = 1024) { _entries = new LeaderboardEntry[Math.Max(1, capacity)]; }

        public int Count => _count;
        public LeaderboardEntry this[int index] => _entries[index];

        public void Add(in LeaderboardEntry entry)
        {
            if (_count == _entries.Length) Array.Resize(ref _entries, _entries.Length * 2);
            _entries[_count++] = entry;
        }

        public void Rank() => Sorting.QuickSort(_entries, _count, ByScoreDescending);

        private sealed class ScoreDescending : IComparer<LeaderboardEntry>
        {
            public int Compare(LeaderboardEntry x, LeaderboardEntry y) => y.Score.CompareTo(x.Score);
        }
    }
}
