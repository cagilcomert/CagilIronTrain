using IronCaravan.Collections;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Riders that come out of the desert in waves. Waves wait in a RingQueue and are fed one after another;
    /// riders come from an ObjectPool. Presentation only: the raid itself is decided by the session and the train.
    /// </summary>
    public sealed class BanditRaid : MonoBehaviour
    {
        private const int MaxRiders = 16;
        private const float StartBehind = 38f, StartOut = 16f;
        private const float Gallop = 11f, FleeSeconds = 3f;

        [SerializeField] private TrackPath track;
        [SerializeField] private TrainFollowView train;
        [Tooltip("Sent in order at every raid.")]
        [SerializeField] private WaveDefinition[] waves;

        private enum Mode { Idle, Chase, Loot, Flee }

        private struct Rider
        {
            public GameObject Go;
            public Transform Transform;
            public float Behind, Out;         // offset from the coupling the riders aim at
            public float GoalBehind, GoalOut;
        }

        private readonly RingQueue<WaveDefinition> _queue = new RingQueue<WaveDefinition>(4);
        private readonly Rider[] _riders = new Rider[MaxRiders];
        private int _count;
        private ObjectPool _pool;
        private Mode _mode;
        private WaveDefinition _wave;
        private int _leftInWave;
        private float _spawnTimer, _fleeTimer, _aim;

        public bool IsLooting => _mode == Mode.Loot;
        public int RiderCount => _count;

        private void Awake()
        {
            for (int i = 0; _pool == null && waves != null && i < waves.Length; i++)
                if (waves[i] != null && waves[i].BanditPrefab != null) _pool = ObjectPool.Create(gameObject, waves[i].BanditPrefab, 6);
        }

        /// <summary>Lines the waves up and sends the first one.</summary>
        public void Attack()
        {
            if (_pool == null) return;
            Clear();
            for (int i = 0; i < waves.Length; i++)
                if (waves[i] != null) _queue.Enqueue(waves[i]);
            _mode = Mode.Chase;
            _aim = train.WeakPointDistance;
            NextWave();
        }

        /// <summary>The coupling is cut: circle the lost wagons.</summary>
        public void Loot() { if (_mode == Mode.Chase) _mode = Mode.Loot; }

        public void Flee()
        {
            if (_mode == Mode.Idle || _mode == Mode.Flee) return;
            _mode = Mode.Flee;
            _fleeTimer = FleeSeconds;
            _queue.Clear();
            _leftInWave = 0;
        }

        public void Clear()
        {
            while (_count > 0) _pool.Release(_riders[--_count].Go);
            _queue.Clear();
            _leftInWave = 0;
            _mode = Mode.Idle;
        }

        private void NextWave()
        {
            if (!_queue.TryDequeue(out _wave)) return;
            _leftInWave = _wave.Count;
            _spawnTimer = _wave.DelayBeforeWave;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_mode == Mode.Idle || dt <= 0f) return;

            if (_leftInWave > 0)
            {
                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    Spawn();
                    _spawnTimer = _wave.SpawnInterval;
                    if (--_leftInWave == 0) NextWave();
                }
            }

            if (_mode == Mode.Flee)
            {
                _fleeTimer -= dt;
                if (_fleeTimer <= 0f) { Clear(); return; }
            }
            else _aim = _mode == Mode.Loot && train.HasLostWagons ? train.LostDistance : train.WeakPointDistance;

            for (int i = 0; i < _count; i++)
            {
                ref var r = ref _riders[i];
                if (_mode == Mode.Flee) { r.GoalOut = StartOut * 3f; r.GoalBehind = StartBehind; }
                r.Behind = Mathf.MoveTowards(r.Behind, r.GoalBehind, Gallop * dt);
                r.Out = Mathf.MoveTowards(r.Out, r.GoalOut, Gallop * 0.6f * dt);

                track.Evaluate(_aim - r.Behind, out var position, out var forward);
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                position -= right * r.Out; // inside the loop, away from the platforms
                position.y += Mathf.Abs(Mathf.Sin(Time.time * 8f + i)) * 0.25f;
                Vector3 facing = _mode == Mode.Flee ? -right - forward * 0.5f : forward;
                r.Transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
            }
        }

        private void Spawn()
        {
            if (_count == MaxRiders) return;
            var go = _pool.Get();
            _riders[_count] = new Rider
            {
                Go = go,
                Transform = go.transform,
                Behind = StartBehind,
                Out = StartOut + _count * 1.5f,
                GoalBehind = (_count % 3 - 1) * 2.4f,
                GoalOut = 2.6f + _count / 3 * 1.6f
            };
            _count++;
        }
    }
}
