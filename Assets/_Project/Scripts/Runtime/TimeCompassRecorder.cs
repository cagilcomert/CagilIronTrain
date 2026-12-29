using System;
using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Records a snapshot every FixedUpdate; holding R rewinds. A full charge covers
    /// the whole recording (10 s) and refills slowly, so the compass is a rescue tool, not a free undo. Zero allocation per tick.
    /// </summary>
    public sealed class TimeCompassRecorder : MonoBehaviour
    {
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private TrainFollowView train;
        [SerializeField, Min(1f)] private float seconds = 10f;
        [Tooltip("Recorded ticks played back per tick: 2 = ten seconds pass in five.")]
        [SerializeField, Range(1, 5)] private int rewindSpeed = 2;
        [SerializeField, Min(0f)] private float rechargePerSecond = 0.2f;

        private TimeCompass _compass;
        private float _charge = 1f;

        public bool IsRewinding { get; private set; }

        /// <summary>0..1, shown on the HUD.</summary>
        public float Charge => _charge;

        /// <summary>Set by the game manager: off in menus and while docked.</summary>
        public bool AllowRewind { get; set; }

        /// <summary>Rewinds as if R were held (tests, gamepad).</summary>
        public bool RewindHeld { get; set; }

        /// <summary>The rewind went back past a raid: the wagons cut off then belong on the train again.</summary>
        public event Action WagonsRestored;

        private void Awake()
        {
            int hz = Mathf.RoundToInt(1f / Time.fixedDeltaTime);
            _compass = new TimeCompass(seconds, hz);
        }

        /// <summary>Forgets the recording but keeps the charge. Needed when a switch changes what distances mean.</summary>
        public void ClearHistory() => _compass.Clear();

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
            bool wants = AllowRewind && (RewindHeld || (keyboard != null && keyboard.rKey.isPressed));
            IsRewinding = wants && _charge > 0f && _compass.Count > 0;
            locomotive.IsRewinding = IsRewinding;

            if (IsRewinding)
            {
                _charge = Mathf.Max(0f, _charge - dt * rewindSpeed / seconds);
                for (int i = 0; i < rewindSpeed && _compass.TryRewind(out var snapshot); i++)
                {
                    locomotive.ApplySnapshot(snapshot);
                    if (train != null && train.HasLostWagons && snapshot.WagonCount > train.Chain.Count) WagonsRestored?.Invoke();
                }
                return;
            }

            if (!wants) _charge = Mathf.Min(1f, _charge + rechargePerSecond * dt);
            int wagons = train != null ? train.Chain.Count : 0;
            _compass.Record(locomotive.CaptureSnapshot(Time.time, wagons));
        }
    }
}
