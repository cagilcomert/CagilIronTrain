using IronCaravan.Collections;
using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Owns the TrainChain and draws wagons following the locomotive in LateUpdate. After a raid it also owns the part
    /// that was cut off, which rolls to a stop and waits. Visuals are indexed by WagonState.ViewId; no searches per frame.
    /// </summary>
    public sealed class TrainFollowView : MonoBehaviour
    {
        public enum Contact { None, Reversed, FromBehind }

        private const float LostBraking = 16f;
        private const float SwitchMargin = 3f;

        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private TrackPath track;
        [SerializeField] private WagonDefinition[] startingWagons;
        [Tooltip("Wagons the depot sells as upgrades, picked in turn. The armored one is sold separately.")]
        [SerializeField] private WagonDefinition[] upgradeWagons;
        [SerializeField, Min(0.1f)] private float spacing = 4.5f;
        [SerializeField, Min(1)] private int maxWagons = 8;

        private readonly TrainChain _chain = new TrainChain();
        private Transform[] _views = new Transform[16];
        private WagonDefinition[] _viewDefinitions = new WagonDefinition[16];
        private int _viewCount;
        private int _upgradeIndex;

        private TrainChain _lost;
        private float _lostSpeed;
        private bool _lostClear; // the train has pulled away at least once

        public TrainChain Chain => _chain;
        public int WagonCount => _chain.Count - 1; // minus the locomotive
        public int MaxWagons => maxWagons;
        public bool HasLostWagons => _lost != null;
        public bool HasRoom => WagonCount + (_lost != null ? _lost.Count : 0) < maxWagons;
        public bool CanAddWagon => HasRoom && NextUpgradeIndex() >= 0;
        public WagonDefinition NextUpgrade => CanAddWagon ? upgradeWagons[NextUpgradeIndex()] : null;
        public WagonDefinition ArmoredWagon { get; private set; }

        /// <summary>Track distance of the first wagon, where passengers get on (the locomotive if there is none).</summary>
        public float BoardingDistance => locomotive.Distance - (WagonCount > 0 ? spacing : 0f);

        /// <summary>Middle of the lost wagons on the current route.</summary>
        public float LostDistance => _lost == null ? 0f : (_lost.Wagons.Head.Value.Distance + _lost.Wagons.Tail.Value.Distance) * 0.5f;

        private void Awake() => ResetToStart();

        /// <summary>Back to the starting consist: destroys bought wagons, rebuilds the chain.</summary>
        public void ResetToStart()
        {
            for (int i = 0; i < _viewCount; i++)
                if (_views[i] != null) Destroy(_views[i].gameObject);
            _viewCount = 0;
            _upgradeIndex = 0;
            _lost = null;
            _chain.Wagons.Clear();

            ArmoredWagon = null;
            for (int i = 0; upgradeWagons != null && i < upgradeWagons.Length; i++)
                if (upgradeWagons[i] != null && upgradeWagons[i].Kind == WagonKind.Armored) ArmoredWagon = upgradeWagons[i];

            _chain.Attach(new WagonState { DefinitionId = -1, ViewId = -1, Mass = 40f });
            if (startingWagons == null) return;
            foreach (var definition in startingWagons)
                if (definition != null) AttachWagon(definition);
            SnapToLocomotive();
        }

        /// <summary>Total cargo capacity (tons) of every wagon behind the locomotive.</summary>
        public float CargoCapacity() => _chain.TotalCapacity();

        /// <summary>Mass of the wagons the locomotive pulls right now, without itself.</summary>
        public float WagonMass() => _chain.TotalMass() - _chain.Locomotive.Value.Mass;

        public string NameOf(in WagonState wagon) => wagon.ViewId < 0 ? "Black Devotion" : _viewDefinitions[wagon.ViewId].DisplayName;

        // ---- Coupling -------------------------------------------------------------------------
        public DLNode<WagonState> AddUpgradeWagon()
        {
            int index = CanAddWagon ? NextUpgradeIndex() : -1;
            if (index < 0) return null;
            _upgradeIndex = index + 1;
            var node = AttachWagon(upgradeWagons[index]);
            SnapToLocomotive();
            return node;
        }

        public DLNode<WagonState> AttachWagon(WagonDefinition definition) => _chain.Attach(CreateState(definition));

        /// <summary>Slots the armored wagon into the middle of the train: O(1) once the spot is found.</summary>
        public bool InsertArmoredWagon()
        {
            if (ArmoredWagon == null || !HasRoom) return false;
            var node = _chain.Locomotive;
            for (int i = WagonCount / 2; i > 0; i--) node = node.Next;
            _chain.InsertAfter(node, CreateState(ArmoredWagon));
            SnapToLocomotive();
            return true;
        }

        /// <summary>Shunting yard, merge sort on the linked list.</summary>
        public void AutoArrange()
        {
            _chain.AutoArrange(TrainChain.BiggestFirst);
            SnapToLocomotive();
        }

        public void TurnWagons()
        {
            _chain.TurnWagons();
            SnapToLocomotive();
        }

        /// <summary>Moves the wagon at <paramref name="index"/> (1 = first wagon) one place towards the locomotive.</summary>
        public bool MoveForward(int index)
        {
            var node = _chain.Locomotive;
            for (int i = 0; i < index && node != null; i++) node = node.Next;
            if (!_chain.MoveForward(node)) return false;
            SnapToLocomotive();
            return true;
        }

        // ---- Raid -----------------------------------------------------------------------------
        /// <summary>Where the bandits aim: the weak coupling, or the tail when all are guarded.</summary>
        public float WeakPointDistance
        {
            get
            {
                var node = _chain.FindWeakCoupling();
                return node != null ? node.Value.Distance - spacing * 0.5f : _chain.Wagons.Tail.Value.Distance;
            }
        }

        /// <summary>Cuts the train at its weak coupling. False when every coupling is guarded or wagons are already lost.</summary>
        public bool Cut(out float capacity)
        {
            capacity = 0f;
            var node = _lost == null ? _chain.FindWeakCoupling() : null;
            if (node == null) return false;
            _lost = _chain.Breakaway(node);
            _lostSpeed = Mathf.Max(0f, locomotive.Speed);
            _lostClear = false;
            capacity = _lost.TotalCapacity();
            return true;
        }

        /// <summary>
        /// Rolls the lost wagons to a stop and reports when the train touches them: reversed onto them with the tail,
        /// or came round the loop and met them from behind.
        /// </summary>
        public Contact TickLost(float dt)
        {
            if (_lost == null) return Contact.None;
            var head = _lost.Wagons.Head;
            _lostSpeed = Mathf.MoveTowards(_lostSpeed, 0f, LostBraking * dt);
            head.Value.Distance += _lostSpeed * dt;

            float gap = track.Delta(head.Value.Distance, _chain.Wagons.Tail.Value.Distance);
            if (!_lostClear)
            {
                _lostClear = gap > spacing + 0.8f;
                return Contact.None;
            }
            if (gap > -spacing && gap <= spacing + 0.05f) return Contact.Reversed;
            float ahead = track.Delta(locomotive.Distance, _lost.Wagons.Tail.Value.Distance);
            return ahead > 0f && ahead <= spacing ? Contact.FromBehind : Contact.None;
        }

        /// <summary>Couples the lost wagons back on the end of the train.</summary>
        public void Recouple()
        {
            if (_lost == null) return;
            _chain.Recouple(_lost);
            _lost = null;
        }

        // ---- Switches -------------------------------------------------------------------------
        /// <summary>Throws a switch if no vehicle stands on the rails that move. Every distance is converted to the new route.</summary>
        public bool TrySwitch(int branch, bool on)
        {
            for (var n = _chain.Locomotive; n != null; n = n.Next)
                if (track.Blocks(branch, n.Value.Distance, SwitchMargin)) return false;
            if (track.Blocks(branch, locomotive.Distance, SwitchMargin)) return false;
            for (var n = _lost?.Wagons.Head; n != null; n = n.Next)
                if (track.Blocks(branch, n.Value.Distance, SwitchMargin)) return false;

            float loco = track.ToMain(locomotive.Distance, out int locoBranch);
            int lostBranch = -1;
            float lost = _lost == null ? 0f : track.ToMain(_lost.Wagons.Head.Value.Distance, out lostBranch);
            if (locoBranch >= 0 || lostBranch >= 0) return false; // on another side line: wait until it is clear

            track.SetBranch(branch, on);
            if (track.FromMain(loco, out float distance)) locomotive.MoveTo(distance);
            if (_lost != null && track.FromMain(lost, out distance)) _lost.Wagons.Head.Value.Distance = distance;
            SnapToLocomotive();
            return true;
        }

        // ---- Drawing --------------------------------------------------------------------------
        /// <summary>Lines every wagon up behind the locomotive at once (no drifting in from old spots).</summary>
        public void SnapToLocomotive()
        {
            if (_chain.Locomotive == null || locomotive == null) return;
            LateUpdate();
        }

        private void LateUpdate()
        {
            var head = _chain.Locomotive;
            if (head == null || locomotive == null || track == null) return;

            head.Value.Distance = locomotive.Distance;
            _chain.Follow(spacing);
            Draw(head.Next);

            if (_lost == null) return;
            _lost.Follow(spacing);
            Draw(_lost.Wagons.Head);
        }

        private void Draw(DLNode<WagonState> first)
        {
            for (var n = first; n != null; n = n.Next)
            {
                int viewId = n.Value.ViewId;
                if (viewId < 0) continue;
                track.Evaluate(n.Value.Distance, out var position, out var forward);
                var view = _views[viewId];
                view.position = position;
                if (forward.sqrMagnitude > 0f) view.rotation = Quaternion.LookRotation(forward);
            }
        }

        private int NextUpgradeIndex()
        {
            int n = upgradeWagons == null ? 0 : upgradeWagons.Length;
            for (int i = 0; i < n; i++)
            {
                int index = (_upgradeIndex + i) % n;
                if (upgradeWagons[index] != null && upgradeWagons[index].Kind != WagonKind.Armored) return index;
            }
            return -1;
        }

        private WagonState CreateState(WagonDefinition definition)
        {
            int viewId = -1;
            if (definition.Prefab != null)
            {
                if (_viewCount == _views.Length)
                {
                    System.Array.Resize(ref _views, _views.Length * 2);
                    System.Array.Resize(ref _viewDefinitions, _views.Length);
                }
                _views[_viewCount] = Instantiate(definition.Prefab, transform).transform;
                _viewDefinitions[_viewCount] = definition;
                viewId = _viewCount++;
            }

            return new WagonState
            {
                DefinitionId = definition.Id,
                ViewId = viewId,
                Mass = definition.Mass,
                Capacity = definition.Capacity,
                Armored = definition.Kind == WagonKind.Armored
            };
        }
    }
}
