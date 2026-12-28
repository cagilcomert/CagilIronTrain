using System;

namespace IronCaravan.Simulation
{
    /// <summary>One stretch of rail between two nodes. Trains run it from From to To.</summary>
    public struct RailLine
    {
        public int From, To;
        public float Length;
        public float Speed; // share of the normal top speed, 0 = no limit set
        public string Name;
        public bool Closed; // not built yet: left out of the graph
    }

    /// <summary>
    /// The map as the route planner sees it: stations and junctions are nodes, rails are edges (LineId = index in Lines).
    /// A storm makes one line slower, so the fastest route bends around it.
    /// Fastest: Dijkstra, O((V + E) log V). FewestLines: BFS, O(V + E). Opening a line rebuilds the graph, O(V + E).
    /// </summary>
    public sealed class RailNetwork : IWeatherModel
    {
        public const float StormSpeed = 0.55f;

        private readonly int _nodeCount;
        private readonly RailLine[] _lines;
        private RoutePlanner _planner;

        public RailNetwork(int nodeCount, RailLine[] lines)
        {
            _nodeCount = nodeCount;
            _lines = lines ?? throw new ArgumentNullException(nameof(lines));
            Rebuild();
        }

        public int NodeCount => _nodeCount;
        public int LineCount => _lines.Length;
        public RailLine Line(int index) => _lines[index];

        /// <summary>Line the storm sits on, -1 = clear sky.</summary>
        public int StormLine { get; set; } = -1;

        public float Factor(in RouteEdge edge) => 1f / SpeedOn(edge.LineId);

        /// <summary>Share of the top speed a train reaches on this line right now.</summary>
        public float SpeedOn(int line) => (_lines[line].Speed > 0f ? _lines[line].Speed : 1f) * (line == StormLine ? StormSpeed : 1f);

        public void SetClosed(int line, bool closed)
        {
            if (_lines[line].Closed == closed) return;
            _lines[line].Closed = closed;
            Rebuild();
        }

        /// <summary>Writes the nodes of the fastest route; returns how many, or -1 when there is no way.</summary>
        public int Fastest(int from, int to, int[] path, out float cost) => _planner.Fastest(from, to, this, path, out cost);

        public int FewestLines(int from, int to, int[] path) => _planner.FewestStops(from, to, path);

        /// <summary>Open line that joins two nodes, or -1. O(E).</summary>
        public int LineBetween(int from, int to)
        {
            for (int i = 0; i < _lines.Length; i++)
                if (!_lines[i].Closed && _lines[i].From == from && _lines[i].To == to) return i;
            return -1;
        }

        private void Rebuild()
        {
            var graph = new RouteGraph(_nodeCount, _lines.Length);
            for (int i = 0; i < _lines.Length; i++)
                if (!_lines[i].Closed) graph.AddEdge(_lines[i].From, _lines[i].To, _lines[i].Length, i);
            _planner = new RoutePlanner(graph);
        }
    }
}
