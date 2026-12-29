using System.Collections.Generic;
using IronCaravan.Collections;
using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Bridge between the track in the scene and the pure RailNetwork: turns stations and switches into nodes, the rails
    /// between them into lines, and answers "which line is the train on" and "which way to that town".
    /// Lines 0..MainLines-1 are the loop, then one line per branch.
    /// </summary>
    public sealed class RailMap
    {
        private struct Node
        {
            public float Main;
            public int Station; // -1 = junction
            public int BranchFrom, BranchTo; // branch that leaves / joins here, or -1
        }

        private readonly TrackPath _track;
        private readonly Node[] _nodes;
        private readonly int[] _stationNode;
        private readonly int[] _path;
        private readonly bool[] _onRoute;
        private readonly bool[] _takeBranch;

        public RailNetwork Network { get; }
        public int MainLines => _nodes.Length;
        /// <summary>Length of the route in metres at full speed; slow lines count for more.</summary>
        public float RouteCost { get; private set; }
        public int RouteLines { get; private set; }
        public int FewestLines { get; private set; }

        public RailMap(TrackPath track, StationMarker[] stations)
        {
            _track = track;
            _nodes = new Node[stations.Length + track.BranchCount * 2];
            int n = 0;
            for (int i = 0; i < stations.Length; i++)
                _nodes[n++] = new Node { Main = stations[i].MainDistance, Station = i, BranchFrom = -1, BranchTo = -1 };
            for (int b = 0; b < track.BranchCount; b++)
            {
                _nodes[n++] = new Node { Main = track.BranchStart(b), Station = -1, BranchFrom = b, BranchTo = -1 };
                _nodes[n++] = new Node { Main = track.BranchEnd(b), Station = -1, BranchFrom = -1, BranchTo = b };
            }
            Sorting.InsertionSort(_nodes, n, new AlongTheLine());

            _stationNode = new int[stations.Length];
            var from = new int[track.BranchCount];
            var to = new int[track.BranchCount];
            for (int i = 0; i < n; i++)
            {
                if (_nodes[i].Station >= 0) _stationNode[_nodes[i].Station] = i;
                if (_nodes[i].BranchFrom >= 0) from[_nodes[i].BranchFrom] = i;
                if (_nodes[i].BranchTo >= 0) to[_nodes[i].BranchTo] = i;
            }

            var lines = new RailLine[n + track.BranchCount];
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                float length = _nodes[next].Main - _nodes[i].Main;
                if (length <= 0f) length += track.MainLength;
                lines[i] = new RailLine { From = i, To = next, Length = length, Speed = 1f, Name = stations[TownAt(i, -1)].DisplayName + " - " + stations[TownAt(next, 1)].DisplayName };
            }
            for (int b = 0; b < track.BranchCount; b++)
                lines[n + b] = new RailLine { From = from[b], To = to[b], Length = track.BranchLength(b), Speed = track.BranchSpeed(b), Name = track.BranchName(b) };

            Network = new RailNetwork(n, lines);
            _path = new int[n];
            _onRoute = new bool[lines.Length];
            _takeBranch = new bool[track.BranchCount];
        }

        public string[] MainLineNames()
        {
            var names = new string[MainLines];
            for (int i = 0; i < names.Length; i++) names[i] = Network.Line(i).Name;
            return names;
        }

        public float NodeMain(int node) => _nodes[node].Main;
        public bool IsOnRoute(int line) => _onRoute[line];
        public bool RouteTakesBranch(int branch) => _takeBranch[branch];

        /// <summary>Line under a point of the current route. O(nodes).</summary>
        public int LineAt(float distance)
        {
            float main = _track.ToMain(distance, out int branch);
            if (branch >= 0) return MainLines + branch;
            int line = MainLines - 1; // before the first node = end of the last line
            for (int i = 0; i < _nodes.Length && _nodes[i].Main <= main; i++) line = i;
            return line;
        }

        /// <summary>
        /// Dijkstra from the train to a station, slower lines costing more. Marks the lines and switches on the way.
        /// False when there is no route.
        /// </summary>
        public bool Plan(float trainDistance, int dockedStation, int target)
        {
            ClearRoute();
            int current = LineAt(trainDistance);
            int start = dockedStation >= 0 ? _stationNode[dockedStation] : Network.Line(current).To;
            int goal = _stationNode[target];

            int count = Network.Fastest(start, goal, _path, out float cost);
            if (count < 0) return false;
            RouteCost = cost;
            RouteLines = count - 1;
            for (int i = 0; i + 1 < count; i++)
            {
                int line = Network.LineBetween(_path[i], _path[i + 1]);
                if (line < 0) continue;
                _onRoute[line] = true;
                if (line >= MainLines) _takeBranch[line - MainLines] = true;
            }
            if (dockedStation < 0) _onRoute[current] = true;
            FewestLines = Network.FewestLines(start, goal, _path) - 1;
            return true;
        }

        public void ClearRoute()
        {
            for (int i = 0; i < _onRoute.Length; i++) _onRoute[i] = false;
            for (int i = 0; i < _takeBranch.Length; i++) _takeBranch[i] = false;
            RouteCost = 0f;
            RouteLines = FewestLines = 0;
        }

        /// <summary>Nearest station from a node, looking backwards (-1) or forwards (+1); used for line names.</summary>
        private int TownAt(int node, int direction)
        {
            int n = _nodes.Length;
            for (int i = 0; i < n; i++, node = (node + direction + n) % n)
                if (_nodes[node].Station >= 0) return _nodes[node].Station;
            return 0;
        }

        private sealed class AlongTheLine : IComparer<Node>
        {
            public int Compare(Node x, Node y) => x.Main.CompareTo(y.Main);
        }
    }
}
