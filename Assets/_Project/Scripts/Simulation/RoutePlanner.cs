using System;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public struct RouteEdge
    {
        public int From;
        public int To;
        public float Length;
        public int LineId;
    }

    /// <summary>Weather multiplier per edge. 1 = clear, larger = slower, +Infinity = line closed.</summary>
    public interface IWeatherModel
    {
        float Factor(in RouteEdge edge);
    }

    /// <summary>Railway network as a forward-star adjacency list (arrays only, no per-station lists).</summary>
    public sealed class RouteGraph
    {
        private readonly int[] _firstEdge;
        private RouteEdge[] _edges;
        private int[] _nextEdge;
        private int _edgeCount;

        public RouteGraph(int stationCount, int edgeCapacity = 16)
        {
            if (stationCount < 1) throw new ArgumentOutOfRangeException(nameof(stationCount));
            _firstEdge = new int[stationCount];
            for (int i = 0; i < stationCount; i++) _firstEdge[i] = -1;
            _edges = new RouteEdge[Math.Max(1, edgeCapacity)];
            _nextEdge = new int[_edges.Length];
        }

        public int StationCount => _firstEdge.Length;
        public int EdgeCount => _edgeCount;

        public void AddEdge(int from, int to, float length, int lineId = 0)
        {
            if ((uint)from >= (uint)StationCount) throw new ArgumentOutOfRangeException(nameof(from));
            if ((uint)to >= (uint)StationCount) throw new ArgumentOutOfRangeException(nameof(to));
            if (length < 0f) throw new ArgumentOutOfRangeException(nameof(length));

            if (_edgeCount == _edges.Length)
            {
                Array.Resize(ref _edges, _edges.Length * 2);
                Array.Resize(ref _nextEdge, _edges.Length);
            }
            _edges[_edgeCount] = new RouteEdge { From = from, To = to, Length = length, LineId = lineId };
            _nextEdge[_edgeCount] = _firstEdge[from];
            _firstEdge[from] = _edgeCount;
            _edgeCount++;
        }

        public void AddTwoWay(int a, int b, float length, int lineId = 0)
        {
            AddEdge(a, b, length, lineId);
            AddEdge(b, a, length, lineId);
        }

        /// <summary>foreach (var e in graph.Edges(u)) - struct iterator, zero allocation.</summary>
        public EdgeIterator Edges(int station) => new EdgeIterator(this, _firstEdge[station]);

        public struct EdgeIterator
        {
            private readonly RouteGraph _graph;
            private int _next;
            private int _current;

            internal EdgeIterator(RouteGraph graph, int first)
            {
                _graph = graph;
                _next = first;
                _current = -1;
            }

            public EdgeIterator GetEnumerator() => this;
            public RouteEdge Current => _graph._edges[_current];

            public bool MoveNext()
            {
                if (_next < 0) return false;
                _current = _next;
                _next = _graph._nextEdge[_current];
                return true;
            }
        }
    }

    /// <summary>
    /// BFS (fewest stops) and Dijkstra (fastest, weather-aware). Buffers are allocated once per graph.
    /// BFS O(V + E). Dijkstra O((V + E) log V) with decrease-key.
    /// </summary>
    public sealed class RoutePlanner
    {
        private readonly RouteGraph _graph;
        private readonly float[] _dist;
        private readonly int[] _prev;
        private readonly RingQueue<int> _frontier;
        private readonly MinHeap<int, float> _open;

        public RoutePlanner(RouteGraph graph)
        {
            _graph = graph ?? throw new ArgumentNullException(nameof(graph));
            int n = graph.StationCount;
            _dist = new float[n];
            _prev = new int[n];
            _frontier = new RingQueue<int>(n);
            _open = new MinHeap<int, float>(n);
        }

        /// <summary>Fewest stations. Writes the path into <paramref name="pathOut"/>; returns its length or -1.</summary>
        public int FewestStops(int start, int goal, int[] pathOut)
        {
            Reset();
            _frontier.Clear();
            _dist[start] = 0f;
            _frontier.Enqueue(start);

            while (_frontier.TryDequeue(out int u))
            {
                if (u == goal) break;
                foreach (var e in _graph.Edges(u))
                {
                    if (!float.IsPositiveInfinity(_dist[e.To])) continue; // already seen
                    _dist[e.To] = _dist[u] + 1f;
                    _prev[e.To] = u;
                    _frontier.Enqueue(e.To);
                }
            }
            return BuildPath(start, goal, pathOut);
        }

        /// <summary>Fastest route around stormy lines. Returns path length or -1; <paramref name="cost"/> is the total.</summary>
        public int Fastest(int start, int goal, IWeatherModel weather, int[] pathOut, out float cost)
        {
            Reset();
            _open.Clear();
            _dist[start] = 0f;
            _open.Push(start, 0f);

            while (_open.Count > 0)
            {
                int u = _open.Pop();
                if (u == goal) break;
                foreach (var e in _graph.Edges(u))
                {
                    float factor = weather == null ? 1f : weather.Factor(e);
                    if (float.IsPositiveInfinity(factor)) continue; // line closed
                    float alt = _dist[u] + e.Length * factor;
                    if (alt >= _dist[e.To]) continue;
                    _dist[e.To] = alt;
                    _prev[e.To] = u;
                    if (!_open.TryUpdatePriority(e.To, alt))
                        _open.Push(e.To, alt);
                }
            }

            cost = _dist[goal];
            return BuildPath(start, goal, pathOut);
        }

        private void Reset()
        {
            for (int i = 0; i < _dist.Length; i++)
            {
                _dist[i] = float.PositiveInfinity;
                _prev[i] = -1;
            }
        }

        private int BuildPath(int start, int goal, int[] pathOut)
        {
            if (float.IsPositiveInfinity(_dist[goal])) return -1;

            int length = 0;
            for (int s = goal; s != -1; s = _prev[s]) length++;
            if (pathOut == null || pathOut.Length < length) return length; // caller only wanted the length

            int i = length - 1;
            for (int s = goal; s != -1; s = _prev[s]) pathOut[i--] = s;
            return length;
        }
    }
}
