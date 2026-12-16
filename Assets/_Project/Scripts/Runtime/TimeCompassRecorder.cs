using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Records a snapshot every FixedUpdate; holding R rewinds. Rewinding burns a charge that refills
    /// slowly, so the compass is a rescue tool, not a free undo. Zero allocation per tick.
    /// </summary>
    public sealed class TimeCompassRecorder : MonoBehaviour
    {
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private TrainFollowView train;
        [SerializeField, Min(1f)] private float seconds = 10f;
        [SerializeField, Min(0.1f)] private float maxRewindSeconds = 4f;
        [SerializeField, Min(0f)] private float rechargePerSecond = 0.2f;

        private TimeCompass _compass;
        private float _charge = 1f;

        public bool IsRewinding { get; private set; }

        /// <summary>0..1, shown on the HUD.</summary>
        public float Charge => _charge;

        /// <summary>Set by the game manager: off in menus and while docked.</summary>
        public bool AllowRewind { get; set; }

        private void Awake()
        {
            int hz = Mathf.RoundToInt(1f / Time.fixedDeltaTime);
            _compass = new TimeCompass(seconds, hz);
        }

        public void ResetCompass()
        {
            _compass.Clear();
            _charge = 1f;
            IsRewinding = false;
            if (locomotive != null) locomotive.IsRewinding = false;
        }

        private void FixedUpdate()
        {
            if (locomotive == null) return;

            float dt = Time.fixedDeltaTime;
            var keyboard = Keyboard.current;
            bool wants = AllowRewind && keyboard != null && keyboard.rKey.isPressed;
            IsRewinding = wants && _charge > 0f && _compass.Count > 0;
            locomotive.IsRewinding = IsRewinding;

            if (IsRewinding)
            {
                _charge = Mathf.Max(0f, _charge - dt / maxRewindSeconds);
                if (_compass.TryRewind(out var snapshot)) locomotive.ApplySnapshot(snapshot);
                return;
            }

            if (!wants) _charge = Mathf.Min(1f, _charge + rechargePerSecond * dt);
            int wagons = train != null ? train.Chain.Count : 0;
            _compass.Record(locomotive.CaptureSnapshot(Time.time, wagons));
        }
    }
}
