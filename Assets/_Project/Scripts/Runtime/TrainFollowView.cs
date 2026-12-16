using IronCaravan.Collections;
using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Owns the TrainChain and draws wagons following the locomotive in LateUpdate.
    /// Visuals are indexed by WagonState.ViewId; references cached once, no searches per frame.
    /// </summary>
    public sealed class TrainFollowView : MonoBehaviour
    {
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private TrackPath track;
        [SerializeField] private WagonDefinition[] startingWagons;
        [Tooltip("Wagons the depot sells as upgrades, picked in turn.")]
        [SerializeField] private WagonDefinition[] upgradeWagons;
        [SerializeField, Min(0.1f)] private float spacing = 4.5f;
        [SerializeField, Min(1)] private int maxWagons = 8;

        private readonly TrainChain _chain = new TrainChain();
        private Transform[] _views = new Transform[16];
        private int _viewCount;
        private int _upgradeIndex;

        public TrainChain Chain => _chain;
        public int WagonCount => _chain.Count - 1; // minus the locomotive
        public bool CanAddWagon => WagonCount < maxWagons && upgradeWagons != null && upgradeWagons.Length > 0;
        public WagonDefinition NextUpgrade => CanAddWagon ? upgradeWagons[_upgradeIndex % upgradeWagons.Length] : null;

        private void Awake() => ResetToStart();

        /// <summary>Back to the starting consist: destroys bought wagons, rebuilds the chain.</summary>
        public void ResetToStart()
        {
            for (int i = 0; i < _viewCount; i++)
                if (_views[i] != null) Destroy(_views[i].gameObject);
            _viewCount = 0;
            _upgradeIndex = 0;
            _chain.Wagons.Clear();

            _chain.Attach(new WagonState { DefinitionId = -1, ViewId = -1, Mass = 40f });
            if (startingWagons == null) return;
            foreach (var definition in startingWagons)
                if (definition != null) AttachWagon(definition);
            SnapToLocomotive();
        }

        /// <summary>Total cargo capacity (tons) of every wagon behind the locomotive.</summary>
        public float CargoCapacity()
        {
            float sum = 0f;
            for (var n = _chain.Locomotive; n != null; n = n.Next) sum += n.Value.Capacity;
            return sum;
        }

        public DLNode<WagonState> AddUpgradeWagon()
        {
            var definition = NextUpgrade;
            if (definition == null) return null;
            _upgradeIndex++;
            var node = AttachWagon(definition);
            SnapToLocomotive();
            return node;
        }

        public DLNode<WagonState> AttachWagon(WagonDefinition definition)
        {
            var state = CreateState(definition);
            return _chain.Attach(state);
        }

        public DLNode<WagonState> InsertWagonAfter(DLNode<WagonState> node, WagonDefinition definition)
        {
            var state = CreateState(definition);
            return _chain.InsertAfter(node, state);
        }

        /// <summary>Cuts the coupling behind the wagon at <paramref name="index"/> (0 = locomotive).</summary>
        public TrainChain BreakawayAfter(int index)
        {
            var node = _chain.Locomotive;
            for (int i = 0; i < index && node != null; i++) node = node.Next;
            return node == null ? null : _chain.Breakaway(node);
        }

        /// <summary>Lines every wagon up behind the locomotive at once (no drifting in from old spots).</summary>
        public void SnapToLocomotive()
        {
            var head = _chain.Locomotive;
            if (head == null || locomotive == null) return;
            float d = locomotive.Distance;
            for (var n = head; n != null; n = n.Next, d -= spacing) n.Value.Distance = d;
            LateUpdate();
        }

        private void LateUpdate()
        {
            var head = _chain.Locomotive;
            if (head == null || locomotive == null || track == null) return;

            head.Value.Distance = locomotive.Distance;
            _chain.Follow(spacing);

            for (var n = head.Next; n != null; n = n.Next)
            {
                int viewId = n.Value.ViewId;
                if (viewId < 0) continue;
                track.Evaluate(n.Value.Distance, out var position, out var forward);
                var view = _views[viewId];
                view.position = position;
                if (forward.sqrMagnitude > 0f) view.rotation = Quaternion.LookRotation(forward);
            }
        }

        private WagonState CreateState(WagonDefinition definition)
        {
            int viewId = -1;
            if (definition.Prefab != null)
            {
                if (_viewCount == _views.Length) System.Array.Resize(ref _views, _views.Length * 2);
                _views[_viewCount] = Instantiate(definition.Prefab, transform).transform;
                viewId = _viewCount++;
            }

            return new WagonState
            {
                DefinitionId = definition.Id,
                ViewId = viewId,
                Mass = definition.Mass,
                Capacity = definition.Capacity
            };
        }
    }
}
