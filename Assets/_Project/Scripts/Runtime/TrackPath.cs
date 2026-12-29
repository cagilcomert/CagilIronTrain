using System;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Polyline loop built from child waypoints, plus branches that can replace a stretch of it. Throwing a switch
    /// changes which rails the loop runs over, so "distance" always means distance along the current route.
    /// "Main distance" is measured on the loop with every switch straight; ToMain and FromMain convert.
    /// Distance -> position is a binary search, O(log n).
    /// </summary>
    public sealed class TrackPath : MonoBehaviour
    {
        /// <summary>A side line that leaves the loop at one waypoint and joins it again at a later one.</summary>
        [Serializable]
        public struct Branch
        {
            public string Name;
            public int From, To;          // waypoint indices on the loop, From < To, branches do not overlap
            public Transform[] Waypoints; // between them
            public GameObject Rails;      // hidden while the branch is not built
            public float Speed;           // share of the normal top speed these rails allow
        }

        [SerializeField] private Transform[] waypoints;
        [SerializeField] private bool loop = true;
        [Tooltip("In order along the loop.")]
        [SerializeField] private Branch[] branches = Array.Empty<Branch>();

        private Vector3[] _points;
        private float[] _cumulative; // distance from start to each point
        private float _length;
        private Vector3[] _mainPoints;
        private float[] _mainCumulative;
        private float _mainLength;
        private float[] _branchLength = Array.Empty<float>();
        private bool[] _on = Array.Empty<bool>();

        public float Length => _length;
        public float MainLength => _mainLength;
        public bool Loop => loop;
        public int BranchCount => branches == null ? 0 : branches.Length;
        public string BranchName(int branch) => branches[branch].Name;
        public float BranchSpeed(int branch) => branches[branch].Speed > 0f ? branches[branch].Speed : 1f;
        public bool IsOn(int branch) => _on[branch];
        public float BranchLength(int branch) => _branchLength[branch];
        public float BranchStart(int branch) => _mainCumulative[branches[branch].From];
        public float BranchEnd(int branch) => _mainCumulative[branches[branch].To];

        private void Awake() => Rebuild();

        /// <summary>Reads the waypoints again and sets every switch straight.</summary>
        public void Rebuild()
        {
            _on = new bool[BranchCount];
            _branchLength = new float[BranchCount];
            _mainLength = Build(out _mainPoints, out _mainCumulative);
            for (int b = 0; b < BranchCount; b++)
            {
                Vector3 previous = _mainPoints[branches[b].From];
                foreach (var wp in branches[b].Waypoints)
                {
                    _branchLength[b] += Vector3.Distance(previous, wp.position);
                    previous = wp.position;
                }
                _branchLength[b] += Vector3.Distance(previous, _mainPoints[branches[b].To]);
            }
            _length = Build(out _points, out _cumulative);
        }

        private float Build(out Vector3[] points, out float[] cumulative)
        {
            int n = waypoints == null ? 0 : waypoints.Length;
            int count = loop && n > 1 ? n + 1 : n;
            for (int b = 0; b < _on.Length; b++)
                if (_on[b]) count += branches[b].Waypoints.Length - (branches[b].To - branches[b].From - 1);

            points = new Vector3[count];
            cumulative = new float[count];
            int write = 0, end = loop && n > 1 ? n + 1 : n;
            for (int i = 0; i < end; i++)
            {
                points[write++] = waypoints[i % n].position;
                for (int b = 0; b < _on.Length; b++)
                {
                    if (!_on[b] || branches[b].From != i) continue;
                    foreach (var wp in branches[b].Waypoints) points[write++] = wp.position;
                    i = branches[b].To - 1;
                    break;
                }
            }

            float length = 0f;
            for (int i = 1; i < count; i++)
            {
                length += Vector3.Distance(points[i - 1], points[i]);
                cumulative[i] = length;
            }
            return length;
        }

        // ---- Switches -------------------------------------------------------------------------
        /// <summary>Throws a switch. Distances change with it: convert them with ToMain before and FromMain after.</summary>
        public void SetBranch(int branch, bool on)
        {
            if (_on[branch] == on) return;
            _on[branch] = on;
            _length = Build(out _points, out _cumulative);
        }

        /// <summary>Shows or hides the rails of a branch.</summary>
        public void ShowBranch(int branch, bool visible)
        {
            if (branches[branch].Rails != null) branches[branch].Rails.SetActive(visible);
        }

        /// <summary>Main distance of a point on the current route; <paramref name="branch"/> tells which side line it is on, or -1.</summary>
        public float ToMain(float distance, out int branch)
        {
            float x = Wrap(distance, _length);
            branch = -1;
            for (int b = 0; b < _on.Length; b++)
            {
                if (!_on[b]) continue;
                float start = BranchStart(b);
                if (x <= start) break;
                if (x < start + _branchLength[b]) { branch = b; return x; }
                x += BranchEnd(b) - start - _branchLength[b];
            }
            return x;
        }

        /// <summary>Current distance of a point on the main loop. False when a branch bypasses it.</summary>
        public bool FromMain(float main, out float distance)
        {
            distance = main;
            for (int b = 0; b < _on.Length; b++)
            {
                if (!_on[b]) continue;
                float start = BranchStart(b), end = BranchEnd(b);
                if (main <= start) break;
                if (main < end) return false;
                distance -= end - start - _branchLength[b];
            }
            return true;
        }

        /// <summary>True when a vehicle here stands on (or within <paramref name="margin"/> of) the rails this switch would move.</summary>
        public bool Blocks(int branch, float distance, float margin)
        {
            float main = ToMain(distance, out int on);
            if (on >= 0) return on == branch;
            return main > BranchStart(branch) - margin && main < BranchEnd(branch) + margin;
        }

        // ---- Lookup ---------------------------------------------------------------------------
        public void Evaluate(float distance, out Vector3 position, out Vector3 forward) =>
            Evaluate(_points, _cumulative, _length, distance, out position, out forward);

        public Vector3 PointOnMain(float mainDistance)
        {
            Evaluate(_mainPoints, _mainCumulative, _mainLength, mainDistance, out var position, out _);
            return position;
        }

        /// <summary>Points of a branch including both ends, for drawing.</summary>
        public Vector3[] BranchPoints(int branch)
        {
            var b = branches[branch];
            var points = new Vector3[b.Waypoints.Length + 2];
            points[0] = _mainPoints[b.From];
            for (int i = 0; i < b.Waypoints.Length; i++) points[i + 1] = b.Waypoints[i].position;
            points[points.Length - 1] = _mainPoints[b.To];
            return points;
        }

        private void Evaluate(Vector3[] points, float[] cumulative, float length, float distance, out Vector3 position, out Vector3 forward)
        {
            if (points == null || points.Length < 2)
            {
                position = transform.position;
                forward = transform.forward;
                return;
            }

            distance = Wrap(distance, length);

            // Binary search for the segment: O(log n).
            int lo = 0, hi = cumulative.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (cumulative[mid] <= distance) lo = mid; else hi = mid;
            }

            float segment = cumulative[hi] - cumulative[lo];
            float t = segment > 0f ? (distance - cumulative[lo]) / segment : 0f;
            position = Vector3.LerpUnclamped(points[lo], points[hi], t);
            forward = (points[hi] - points[lo]).normalized;
        }

        private float Wrap(float distance, float length) => loop ? Mathf.Repeat(distance, length) : Mathf.Clamp(distance, 0f, length);

        /// <summary>Signed shortest distance along the loop from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public float Delta(float from, float to)
        {
            float d = to - from;
            if (!loop || _length <= 0f) return d;
            d = Mathf.Repeat(d, _length);
            return d > _length * 0.5f ? d - _length : d;
        }

        /// <summary>Main distance of the loop point closest to <paramref name="worldPosition"/>. O(n).</summary>
        public float ClosestDistance(Vector3 worldPosition)
        {
            if (_mainPoints == null || _mainPoints.Length < 2) Rebuild();
            float best = float.MaxValue, bestDistance = 0f;
            for (int i = 1; i < _mainPoints.Length; i++)
            {
                Vector3 a = _mainPoints[i - 1], ab = _mainPoints[i] - a;
                float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(worldPosition - a, ab) / ab.sqrMagnitude) : 0f;
                float sq = (a + ab * t - worldPosition).sqrMagnitude;
                if (sq < best)
                {
                    best = sq;
                    bestDistance = _mainCumulative[i - 1] + t * ab.magnitude;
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
