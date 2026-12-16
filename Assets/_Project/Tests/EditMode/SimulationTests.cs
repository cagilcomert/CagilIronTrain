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
}
