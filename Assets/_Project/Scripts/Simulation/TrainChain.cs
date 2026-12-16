using System.Collections.Generic;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    /// <summary>Runtime state of one wagon. Definitions (mass, capacity...) live in WagonDefinition assets.</summary>
    public struct WagonState
    {
        public int DefinitionId;
        public int ViewId;      // index of the visual in the view layer, -1 = none
        public float Distance;  // distance along the track
        public float Load;
        public float Mass;
        public int Capacity;
    }

    /// <summary>
    /// The train as a doubly linked list. Head is always the locomotive.
    /// Breakaway = SplitAfter, recoupling = Concat, turntable = Reverse.
    /// </summary>
    public sealed class TrainChain
    {
        private readonly DoublyLinkedList<WagonState> _chain;

        public TrainChain() { _chain = new DoublyLinkedList<WagonState>(); }
        private TrainChain(DoublyLinkedList<WagonState> chain) { _chain = chain; }

        public DoublyLinkedList<WagonState> Wagons => _chain;
        public DLNode<WagonState> Locomotive => _chain.Head;
        public int Count => _chain.Count;

        /// <summary>O(1)</summary>
        public DLNode<WagonState> Attach(in WagonState state) => _chain.AddLast(state);

        /// <summary>O(1): an armoured wagon slots in mid-train.</summary>
        public DLNode<WagonState> InsertAfter(DLNode<WagonState> node, in WagonState state) => _chain.InsertAfter(node, state);

        /// <summary>O(1)</summary>
        public void Remove(DLNode<WagonState> node) => _chain.Remove(node);

        /// <summary>Bandits cut the coupling behind <paramref name="node"/>; the rear part becomes its own chain.</summary>
        public TrainChain Breakaway(DLNode<WagonState> node) => new TrainChain(_chain.SplitAfter(node));

        /// <summary>The detached part is coupled back on the end. <paramref name="other"/> becomes empty.</summary>
        public void Recouple(TrainChain other) => _chain.Concat(other._chain);

        /// <summary>O(n)</summary>
        public void Turntable() => _chain.Reverse();

        /// <summary>Each wagon follows the one ahead at a fixed spacing. O(n), zero allocation.</summary>
        public void Follow(float spacing)
        {
            var head = _chain.Head;
            if (head == null) return;
            for (var n = head.Next; n != null; n = n.Next)
                n.Value.Distance = n.Prev.Value.Distance - spacing;
        }

        public float TotalMass()
        {
            float total = 0f;
            for (var n = _chain.Head; n != null; n = n.Next) total += n.Value.Mass + n.Value.Load;
            return total;
        }

        /// <summary>Shunting yard Auto-Arrange: merge sort on the wagons behind the locomotive, relinking nodes.</summary>
        public void AutoArrange(IComparer<WagonState> comparer)
        {
            var head = _chain.Head;
            if (head == null || head.Next == null) return;
            var wagons = _chain.SplitAfter(head);
            wagons.MergeSort(comparer);
            _chain.Concat(wagons);
        }
    }
}
