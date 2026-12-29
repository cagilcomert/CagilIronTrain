using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronCaravan.Runtime
{
    /// <summary>"Black Devotion". Thin bridge: reads throttle input, integrates distance on the track at 50 Hz.</summary>
    public sealed class LocomotiveController : MonoBehaviour
    {
        [SerializeField] private TrackPath track;
        [SerializeField, Min(0f)] private float maxSpeed = 12f;
        [SerializeField, Min(0f)] private float acceleration = 3f;
        [SerializeField, Min(0f)] private float braking = 6f;
        [SerializeField, Min(0f)] private float handbrake = 14f;
        [SerializeField, Min(0f)] private float drag = 0.5f;

        private Transform _transform;
        private float _throttle;
        private bool _handbrake;

        public float Distance { get; private set; }
        public float Speed { get; private set; }
        public float FullSpeed => maxSpeed;
        public float MaxSpeed => maxSpeed * SpeedFactor;
        public float Throttle => _throttle;

        /// <summary>While true the Time Compass drives the locomotive instead of physics.</summary>
        public bool IsRewinding { get; set; }

        /// <summary>False in menus and while docked: the train ignores the keyboard.</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>Weather multiplier on top speed (salt storm &lt; 1).</summary>
        public float SpeedFactor { get; set; } = 1f;

        /// <summary>Heavier trains pull away slower: multiplier on acceleration and braking.</summary>
        public float MassFactor { get; set; } = 1f;

        private void Awake() => _transform = transform;

        private void Update()
        {
            _throttle = 0f;
            _handbrake = false;
            var keyboard = Keyboard.current;
            if (keyboard == null || !InputEnabled) return;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) _throttle += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) _throttle -= 1f;
            _handbrake = keyboard.spaceKey.isPressed;
        }

        private void FixedUpdate()
        {
            if (IsRewinding) return;

            float dt = Time.fixedDeltaTime;
            if (_handbrake) Speed = Mathf.MoveTowards(Speed, 0f, handbrake * MassFactor * dt);
            else if (_throttle > 0f) Speed += acceleration * MassFactor * dt;
            else if (_throttle < 0f) Speed -= braking * MassFactor * dt;
            else Speed = Mathf.MoveTowards(Speed, 0f, drag * dt);

            float top = MaxSpeed;
            if (Speed > top) Speed = Mathf.MoveTowards(Speed, top, braking * dt); // storm eases speed down
            Speed = Mathf.Max(Speed, -maxSpeed * 0.3f);
            Distance += Speed * dt;
        }

        private void LateUpdate()
        {
            if (track == null) return;
            track.Evaluate(Distance, out var position, out var forward);
            _transform.position = position;
            if (forward.sqrMagnitude > 0f) _transform.rotation = Quaternion.LookRotation(forward);
        }

        public void Stop() => Speed = 0f;

        /// <summary>Same place, new distance: used when a switch changes the length of the route.</summary>
        public void MoveTo(float distance) => Distance = distance;

        public void ResetTo(float distance)
        {
            Distance = distance;
            Speed = 0f;
            IsRewinding = false;
        }

        public TrainSnapshot CaptureSnapshot(float time, int wagonCount) => new TrainSnapshot
        {
            Time = time,
            Distance = Distance,
            Speed = Speed,
            WagonCount = wagonCount
        };

        public void ApplySnapshot(in TrainSnapshot snapshot)
        {
            Distance = snapshot.Distance;
            Speed = snapshot.Speed;
        }
    }
}
