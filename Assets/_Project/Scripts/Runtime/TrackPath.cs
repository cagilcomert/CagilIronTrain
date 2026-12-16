using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Polyline track built from child waypoints. Distance -> position lookup, cached in Awake.</summary>
    public sealed class TrackPath : MonoBehaviour
    {
        [SerializeField] private Transform[] waypoints;
        [SerializeField] private bool loop = true;

        private Vector3[] _points;
        private float[] _cumulative; // distance from start to each point
        private float _length;

        public float Length => _length;
        public bool Loop => loop;

        private void Awake() => Rebuild();

        public void Rebuild()
        {
            int n = waypoints == null ? 0 : waypoints.Length;
            int count = loop && n > 1 ? n + 1 : n;
            _points = new Vector3[count];
            _cumulative = new float[count];
            for (int i = 0; i < count; i++)
                _points[i] = waypoints[i % n].position;

            _length = 0f;
            for (int i = 1; i < count; i++)
            {
                _length += Vector3.Distance(_points[i - 1], _points[i]);
                _cumulative[i] = _length;
            }
        }

        public void Evaluate(float distance, out Vector3 position, out Vector3 forward)
        {
            if (_points == null || _points.Length < 2)
            {
                position = transform.position;
                forward = transform.forward;
                return;
            }

            distance = loop ? Mathf.Repeat(distance, _length) : Mathf.Clamp(distance, 0f, _length);

            // Binary search for the segment: O(log n).
            int lo = 0, hi = _cumulative.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_cumulative[mid] <= distance) lo = mid; else hi = mid;
            }

            float segment = _cumulative[hi] - _cumulative[lo];
            float t = segment > 0f ? (distance - _cumulative[lo]) / segment : 0f;
            position = Vector3.LerpUnclamped(_points[lo], _points[hi], t);
            forward = (_points[hi] - _points[lo]).normalized;
        }


        /// <summary>Signed shortest distance along the loop from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public float Delta(float from, float to)
        {
            float d = to - from;
            if (!loop || _length <= 0f) return d;
            d = Mathf.Repeat(d, _length);
            return d > _length * 0.5f ? d - _length : d;
        }

        /// <summary>Track distance of the point on the track closest to <paramref name="worldPosition"/>. O(n).</summary>
        public float ClosestDistance(Vector3 worldPosition)
        {
            if (_points == null || _points.Length < 2) Rebuild();
            float best = float.MaxValue, bestDistance = 0f;
            for (int i = 1; i < _points.Length; i++)
            {
                Vector3 a = _points[i - 1], ab = _points[i] - a;
                float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(worldPosition - a, ab) / ab.sqrMagnitude) : 0f;
                float sq = (a + ab * t - worldPosition).sqrMagnitude;
                if (sq < best)
                {
                    best = sq;
                    bestDistance = _cumulative[i - 1] + t * ab.magnitude;
                }
            }
            return bestDistance;
        }

        private void OnDrawGizmos()
        {
            if (waypoints == null || waypoints.Length < 2) return;
            Gizmos.color = new Color(0.88f, 0.55f, 0.29f);
            for (int i = 1; i < waypoints.Length; i++)
                if (waypoints[i - 1] && waypoints[i]) Gizmos.DrawLine(waypoints[i - 1].position, waypoints[i].position);
            if (loop && waypoints[0] && waypoints[waypoints.Length - 1])
                Gizmos.DrawLine(waypoints[waypoints.Length - 1].position, waypoints[0].position);
        }
    }
}
