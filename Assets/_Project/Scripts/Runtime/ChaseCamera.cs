using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Smooth third-person follow, a top-down overview, and a slow menu orbit. Runs after the train moves.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class ChaseCamera : MonoBehaviour
    {
        public enum Mode { Orbit, Chase, Overview, Station }

        [SerializeField] private Transform target;
        [SerializeField] private Vector3 chaseOffset = new Vector3(0f, 6.5f, -12f);
        [SerializeField, Min(0f)] private float lookAhead = 6f;
        [SerializeField, Min(0.01f)] private float smoothTime = 0.35f;
        [SerializeField] private Vector3 overviewPosition = new Vector3(0f, 62f, -38f);
        [SerializeField] private Vector3 orbitCenter = Vector3.zero;
        [SerializeField, Min(1f)] private float orbitRadius = 58f;
        [SerializeField, Min(1f)] private float orbitHeight = 26f;
        [SerializeField] private float orbitDegreesPerSecond = 4f;

        private Transform _transform;
        private Vector3 _velocity;
        private float _orbitAngle;
        private float _shake;
        private Vector3 _stationPosition, _stationLook;

        public Mode CurrentMode { get; private set; } = Mode.Orbit;

        private void Awake() => _transform = transform;

        public void SetMode(Mode mode, bool snap = false)
        {
            CurrentMode = mode;
            if (!snap) return;
            Desired(out var position, out var look);
            _transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
            _velocity = Vector3.zero;
        }

        /// <summary>Cuts to a fixed view of a platform while passengers board.</summary>
        public void ShowStation(Vector3 position, Vector3 look)
        {
            _stationPosition = position;
            _stationLook = look;
            SetMode(Mode.Station, true);
        }

        public void ToggleOverview() => SetMode(CurrentMode == Mode.Overview ? Mode.Chase : Mode.Overview);

        public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (Time.timeScale <= 0f) return;
            if (CurrentMode == Mode.Orbit) _orbitAngle += orbitDegreesPerSecond * dt;

            Desired(out var position, out var look);
            _transform.position = Vector3.SmoothDamp(_transform.position, position, ref _velocity, smoothTime, Mathf.Infinity, dt);
            var rotation = Quaternion.LookRotation(look - _transform.position);
            _transform.rotation = Quaternion.Slerp(_transform.rotation, rotation, 1f - Mathf.Exp(-6f * dt));

            if (_shake > 0f)
            {
                _transform.position += Random.insideUnitSphere * _shake;
                _shake = Mathf.MoveTowards(_shake, 0f, dt * 1.5f);
            }
        }

        private void Desired(out Vector3 position, out Vector3 look)
        {
            if (CurrentMode == Mode.Chase && target != null)
            {
                position = target.TransformPoint(chaseOffset);
                look = target.position + target.forward * lookAhead + Vector3.up;
                return;
            }

            if (CurrentMode == Mode.Station)
            {
                position = _stationPosition;
                look = _stationLook;
                return;
            }

            if (CurrentMode == Mode.Overview)
            {
                position = overviewPosition;
                look = target != null ? Vector3.Lerp(orbitCenter, target.position, 0.35f) : orbitCenter;
                return;
            }

            float rad = _orbitAngle * Mathf.Deg2Rad;
            position = orbitCenter + new Vector3(Mathf.Sin(rad) * orbitRadius, orbitHeight, -Mathf.Cos(rad) * orbitRadius);
            look = orbitCenter;
        }
    }
}
