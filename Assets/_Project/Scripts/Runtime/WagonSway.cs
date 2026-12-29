using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Rocks the model of a wagon while it rolls. Sits on Wagon_Base, so every wagon variant has it;
    /// heavy kinds only override the amount. Moves the model child, never the root the train follows with.
    /// </summary>
    public sealed class WagonSway : MonoBehaviour
    {
        private const float FullSpeed = 12f;

        [SerializeField] private Transform model;
        [SerializeField, Range(0f, 5f)] private float degrees = 1.2f;
        [SerializeField, Min(0f)] private float rocksPerMetre = 0.16f;

        private Transform _transform;
        private Vector3 _last;
        private float _travelled, _amount;

        private void Awake()
        {
            _transform = transform;
            _last = _transform.position;
            _travelled = _transform.GetSiblingIndex() * 1.7f; // neighbours do not rock in step
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (model == null || dt <= 0f) return;

            float moved = Vector3.Distance(_transform.position, _last);
            _last = _transform.position;
            if (moved > 5f) return; // placed somewhere else, not driven there

            _travelled += moved;
            _amount = Mathf.MoveTowards(_amount, Mathf.Clamp01(moved / dt / FullSpeed), dt * 2f);
            model.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_travelled * rocksPerMetre * Mathf.PI * 2f) * degrees * _amount);
        }
    }
}
