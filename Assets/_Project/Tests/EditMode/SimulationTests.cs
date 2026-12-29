using IronCaravan.Simulation;
using NUnit.Framework;

namespace IronCaravan.Tests
{
    public class TrackEditHistoryTests
    {
        [Test]
        public void Undo200Steps_RestoresInitialMap()
        {
            var map = new TrackMap(16, 16);
            var initial = map.Clone();
            var history = new TrackEditHistory();
            var r = new System.Random(42);

            for (int i = 0; i < 200; i++)
                history.Do(new PlaceTrackCommand(map, r.Next(16), r.Next(16), (byte)r.Next(1, 6)));

            while (history.CanUndo) history.Undo();
            Assert.IsTrue(map.ContentEquals(initial));
        }

        [Test]
        public void Redo_ReappliesUndoneEdit()
        {
            var map = new TrackMap(4, 4);
            var history = new TrackEditHistory();
            history.Do(new PlaceTrackCommand(map, 1, 1, 3));
            history.Undo();
            Assert.AreEqual(0, map.Get(1, 1));
            history.Redo();
            Assert.AreEqual(3, map.Get(1, 1));
        }
    }

    public class TrainChainTests
    {
        [Test]
        public void Breakaway_ThenRecouple_KeepsCount()
        {
            var train = new TrainChain();
            var loco = train.Attach(new WagonState { DefinitionId = 0, Mass = 40 });
            var w1 = train.Attach(new WagonState { DefinitionId = 1, Mass = 10 });
            train.Attach(new WagonState { DefinitionId = 2, Mass = 10 });

            var lost = train.Breakaway(w1);
            Assert.AreEqual(2, train.Count);
            Assert.AreEqual(1, lost.Count);

            train.Recouple(lost);
            Assert.AreEqual(3, train.Count);
            Assert.AreEqual(60f, train.TotalMass(), 0.001f);
            Assert.AreSame(loco, train.Locomotive);
        }
    }

    public class TimeCompassTests
    {
        [Test]
        public void TenSecondsAt50Hz_Holds500()
        {
            var compass = new TimeCompass(10f, 50);
            for (int i = 0; i < 800; i++) compass.Record(new TrainSnapshot { Time = i });
            Assert.AreEqual(500, compass.Count);
            Assert.IsTrue(compass.TryRewind(out var s));
            Assert.AreEqual(799f, s.Time);
        }
    }

    public class RoutePlannerTests
    {
        private sealed class StormOnLine1 : IWeatherModel
        {
            public float Factor(in RouteEdge edge) => edge.LineId == 1 ? 10f : 1f;
        }

        [Test]
        public void Bfs_FindsFewestStops_DijkstraAvoidsStorm()
        {
            // 0 -1- 3 is a short direct line in a storm; 0-1-2-3 is the clear detour.
            var g = new RouteGraph(4);
            g.AddTwoWay(0, 3, 5f, 1);
            g.AddTwoWay(0, 1, 5f);
            g.AddTwoWay(1, 2, 5f);
            g.AddTwoWay(2, 3, 5f);
            var planner = new RoutePlanner(g);
            var path = new int[4];

            Assert.AreEqual(2, planner.FewestStops(0, 3, path));
            Assert.AreEqual(0, path[0]); Assert.AreEqual(3, path[1]);

            int len = planner.Fastest(0, 3, new StormOnLine1(), path, out float cost);
            Assert.AreEqual(4, len);
            Assert.AreEqual(15f, cost, 0.001f);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, path);
        }
    }

    public class ShuntingTests
    {
        private static TrainChain Train(params int[] capacities)
        {
            var t = new TrainChain();
            t.Attach(new WagonState { DefinitionId = -1 });
            for (int i = 0; i < capacities.Length; i++) t.Attach(new WagonState { DefinitionId = i, Capacity = capacities[i] });
            return t;
        }

        private static string Order(TrainChain t)
        {
            string s = "";
            for (var n = t.Locomotive.Next; n != null; n = n.Next) s += n.Value.DefinitionId;
            return s;
        }

        [Test]
        public void AutoArrange_BiggestFirst_IsStable()
        {
            var t = Train(20, 30, 25, 30);
            var loco = t.Locomotive;
            t.AutoArrange(TrainChain.BiggestFirst);
            Assert.AreEqual("1320", Order(t)); // both 30s keep their order
            Assert.AreSame(loco, t.Locomotive);
            Assert.AreEqual(5, t.Count);
        }

        [Test]
        public void MoveForward_And_TurnWagons_KeepLocomotiveInFront()
        {
            var t = Train(1, 2, 3);
            Assert.IsFalse(t.MoveForward(t.Locomotive.Next));
            Assert.IsTrue(t.MoveForward(t.Wagons.Tail));
            Assert.AreEqual("021", Order(t));
            t.TurnWagons();
            Assert.AreEqual("120", Order(t));
            Assert.AreEqual(-1, t.Locomotive.Value.DefinitionId);
        }

        [Test]
        public void WeakCoupling_ArmoredWagonGuardsBothSides()
        {
            var t = Train(1, 2);
            Assert.AreEqual(0, t.FindWeakCoupling().Value.DefinitionId);
            t.InsertAfter(t.Locomotive.Next, new WagonState { DefinitionId = 9, Armored = true });
            Assert.IsNull(t.FindWeakCoupling());
            t.Attach(new WagonState { DefinitionId = 3 });
            var lost = t.Breakaway(t.FindWeakCoupling());
            Assert.AreEqual(1, lost.Count);
        }
    }

    public class RailNetworkTests
    {
        // 0 -> 1 -> 2 is the main line, line 2 is the shortcut 0 -> 2, line 3 leads home.
        private static RailNetwork Net(bool closed) => new RailNetwork(3, new[]
        {
            new RailLine { From = 0, To = 1, Length = 10f },
            new RailLine { From = 1, To = 2, Length = 10f },
            new RailLine { From = 0, To = 2, Length = 15f, Closed = closed },
            new RailLine { From = 2, To = 0, Length = 10f },
        });

        [Test]
        public void Fastest_UsesOpenShortcut_AndAvoidsStorm()
        {
            var net = Net(true);
            var path = new int[3];
            Assert.AreEqual(3, net.Fastest(0, 2, path, out float cost));
            Assert.AreEqual(20f, cost, 1e-3f);

            net.SetClosed(2, false);
            Assert.AreEqual(2, net.Fastest(0, 2, path, out cost));
            Assert.AreEqual(15f, cost, 1e-3f);

            net.StormLine = 2; // the shortcut now costs 27
            Assert.AreEqual(3, net.Fastest(0, 2, path, out cost));
            Assert.AreEqual(2, net.FewestLines(0, 2, path)); // BFS does not care about weather
            Assert.AreEqual(2, net.LineBetween(0, 2));
        }

        [Test]
        public void SlowSideLine_IsOnlyWorthItInAStorm()
        {
            var net = new RailNetwork(2, new[]
            {
                new RailLine { From = 0, To = 1, Length = 67f, Speed = 1f },
                new RailLine { From = 1, To = 0, Length = 60f, Speed = 0.75f },
            });
            Assert.AreEqual(1f, net.SpeedOn(0), 1e-4f);
            Assert.Less(net.SpeedOn(1), net.SpeedOn(0));
            net.StormLine = 0;
            Assert.Less(net.SpeedOn(0), net.SpeedOn(1));
        }
    }

    public class CanyonPuzzleTests
    {
        private const byte N = CanyonPuzzle.North, E = CanyonPuzzle.East, S = CanyonPuzzle.South, W = CanyonPuzzle.West;

        private static readonly int[,] Solution =
        {
            { 0, 2, E | W }, { 1, 2, N | W }, { 1, 1, N | S }, { 1, 0, S | E }, { 2, 0, E | W }, { 3, 0, S | W },
            { 3, 1, N | S }, { 3, 2, N | E }, { 4, 2, E | W }, { 5, 2, N | W }, { 5, 1, N | S }, { 5, 0, S | E },
            { 6, 0, E | W }, { 7, 0, S | W }, { 7, 1, N | S }, { 7, 2, N | E }, { 8, 2, E | W },
        };

        [Test]
        public void KnownRoute_Solves_UndoBreaksIt_RedoFixesIt()
        {
            var p = new CanyonPuzzle();
            Assert.IsFalse(p.IsSolved());
            for (int i = 0; i < Solution.GetLength(0); i++)
                Assert.IsTrue(p.Place(Solution[i, 0], Solution[i, 1], (byte)Solution[i, 2]));
            Assert.IsTrue(p.IsSolved());
            p.Undo();
            Assert.IsFalse(p.IsSolved());
            p.Redo();
            Assert.IsTrue(p.IsSolved());
        }

        [Test]
        public void Rocks_CannotBeBuiltOn()
        {
            var p = new CanyonPuzzle();
            Assert.IsFalse(p.Place(4, 0, E | W));
            Assert.IsFalse(p.CanUndo);
        }
    }
}
