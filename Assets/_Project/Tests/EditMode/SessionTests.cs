using IronCaravan.Simulation;
using NUnit.Framework;

namespace IronCaravan.Tests
{
    public class CaravanSessionTests
    {
        private static SessionConfig Config(bool events = false, bool passengers = false) => new SessionConfig
        {
            Cargo = new[]
            {
                new CargoType { Name = "Coal", BasePrice = 10, Weight = 2f, Rarity = 0 },
                new CargoType { Name = "Spice", BasePrice = 40, Weight = 1f, Rarity = 2 },
            },
            Stations = new[]
            {
                new StationConfig { Name = "A", Produces = new[] { 0 }, Demands = new[] { 1 } },
                new StationConfig { Name = "B", Produces = new[] { 1 }, Demands = new[] { 0 } },
                new StationConfig { Name = "C" },
            },
            StartGold = 200,
            CargoCapacity = 10f,
            Seats = 3,
            RandomEvents = events,
            SpawnPassengers = passengers,
            DayLength = 100f,
        };

        [Test]
        public void Trading_RequiresDocking()
        {
            var s = new CaravanSession(Config());
            Assert.AreEqual(0, s.Buy(0, 1));
            s.Dock(0);
            Assert.AreEqual(1, s.Buy(0, 1));
        }

        [Test]
        public void Buy_LimitedByCapacityAndGold()
        {
            var s = new CaravanSession(Config());
            s.Dock(0);
            int bought = s.Buy(0, 100); // 2 t per crate, 10 t hold
            Assert.AreEqual(5, bought);
            Assert.AreEqual(10f, s.CargoWeight, 1e-4f);
            Assert.AreEqual(0, s.Buy(1, 1));
            Assert.Less(s.Gold, 200);
        }

        [Test]
        public void ProducerSellsCheap_DemanderBuysHigh()
        {
            var s = new CaravanSession(Config());
            Assert.Less(s.BuyPrice(0, 0), s.SellPrice(1, 0));
        }

        [Test]
        public void BuyThenSellElsewhere_MakesProfit()
        {
            var s = new CaravanSession(Config());
            s.Dock(0);
            s.Buy(0, 5);
            s.Undock();
            s.Dock(1);
            s.SellAll();
            Assert.Greater(s.Gold, 200);
            Assert.AreEqual(0f, s.CargoWeight, 1e-4f);
        }

        [Test]
        public void AutoLoad_OnlyBuysProfitableCargo()
        {
            var s = new CaravanSession(Config());
            s.Dock(0);
            s.AutoLoad();
            Assert.Greater(s.Held(0), 0);
            Assert.AreEqual(0, s.Held(1)); // spice is demanded at A: expensive here
        }

        [Test]
        public void Passengers_BoardAndPayOnArrival()
        {
            var s = new CaravanSession(Config());
            var p = s.SpawnPassenger(0, false);
            var report = s.Dock(0);
            Assert.AreEqual(1, report.Boarded);
            Assert.AreEqual(1, s.Onboard);
            s.Undock();

            var arrive = s.Dock(p.DestinationStation);
            Assert.AreEqual(1, arrive.Delivered);
            Assert.AreEqual(s.Fare(p), arrive.Fares);
            Assert.AreEqual(0, s.Onboard);
        }

        [Test]
        public void Boarding_RespectsSeats_VipFirst()
        {
            var s = new CaravanSession(Config());
            for (int i = 0; i < 4; i++) s.SpawnPassenger(0, false);
            var vip = s.SpawnPassenger(0, true);
            s.Dock(0);
            Assert.AreEqual(3, s.Onboard);
            Assert.GreaterOrEqual(s.PassengersFor(vip.DestinationStation), 1);
        }

        [Test]
        public void Boarding_OneByOne_VipFirst_ThenArrivalOrder()
        {
            var s = new CaravanSession(Config());
            var first = s.SpawnPassenger(0, false);
            var second = s.SpawnPassenger(0, false);
            var vip = s.SpawnPassenger(0, true);

            var report = s.Dock(0, boardNow: false);
            Assert.AreEqual(0, report.Boarded);
            Assert.AreEqual(3, s.WaitingAt(0));

            Assert.IsTrue(s.TryBoardNext(out var p)); Assert.AreSame(vip, p);
            Assert.IsTrue(s.TryBoardNext(out p)); Assert.AreSame(first, p);
            Assert.IsTrue(s.TryBoardNext(out p)); Assert.AreSame(second, p);
            Assert.IsFalse(s.TryBoardNext(out _)); // three seats, train is full
        }

        [Test]
        public void LateArrival_BoardsWhileDocked_NotAfterDeparture()
        {
            var s = new CaravanSession(Config());
            s.Dock(0, boardNow: false);
            s.SpawnPassenger(0, false);
            Assert.IsTrue(s.TryBoardNext(out _));
            s.SpawnPassenger(0, false);
            s.Undock();
            Assert.IsFalse(s.TryBoardNext(out _));
        }

        [Test]
        public void CutWagons_ThenRecouple_RestoresCratesAndCapacity()
        {
            var s = new CaravanSession(Config());
            s.Dock(0); s.Buy(0, 4); s.Undock(); // 4 crates, 8 t of 10 t
            s.CutWagons(5f);
            Assert.AreEqual(2, s.Held(0));
            Assert.AreEqual(2, s.CutCrates);
            Assert.AreEqual(5f, s.CargoCapacity, 1e-4f);

            Assert.AreEqual(2, s.RecoupleWagons());
            Assert.AreEqual(4, s.Held(0));
            Assert.AreEqual(8f, s.CargoWeight, 1e-4f);
            Assert.AreEqual(10f, s.CargoCapacity, 1e-4f);
            Assert.IsFalse(s.HasCutWagons);
        }

        [Test]
        public void CutWagons_AreLootedAfterAWhile_ButCanStillBeFetched()
        {
            var s = new CaravanSession(Config());
            s.Dock(0); s.Buy(0, 4); s.Undock();
            s.CutWagons(5f);
            for (int i = 0; i < 500; i++) s.Tick(0.1f);
            Assert.AreEqual(2, s.CratesLost);
            Assert.AreEqual(0, s.RecoupleWagons());
            Assert.AreEqual(2, s.Held(0));
            Assert.AreEqual(10f, s.CargoCapacity, 1e-4f);
        }

        [Test]
        public void Timings_DecideWhenEventsHappen()
        {
            var cfg = Config(events: true);
            var never = new TimeRange(9999f, 9999f);
            cfg.Timings = new EventTimings { FirstStorm = new TimeRange(5f, 5f), StormSeconds = 8f, FirstVip = never, FirstBoom = never, FirstBandits = never };
            var s = new CaravanSession(cfg);
            for (int i = 0; i < 45; i++) s.Tick(0.1f);
            Assert.IsFalse(s.StormOn(0));
            for (int i = 0; i < 10; i++) s.Tick(0.1f);
            Assert.IsTrue(s.StormOn(0));
            for (int i = 0; i < 90; i++) s.Tick(0.1f);
            Assert.IsFalse(s.StormOn(0));
        }

        [Test]
        public void TopTrades_MatchesFullSearch()
        {
            var s = new CaravanSession(Config());
            var top = new Trade[5];
            int n = s.TopTrades(5, top);
            Assert.Greater(n, 0);
            float best = 0f;
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                    for (int c = 0; c < 2; c++)
                        if (a != b) best = System.Math.Max(best, (s.SellPrice(b, c) - s.BuyPrice(a, c)) / s.Cargo(c).Weight);
            Assert.AreEqual(best, top[0].ProfitPerTon, 1e-3f);
            for (int i = 1; i < n; i++) Assert.LessOrEqual(top[i].ProfitPerTon, top[i - 1].ProfitPerTon);
        }

        [Test]
        public void Upgrades_CostGoldAndGrowCapacity()
        {
            var cfg = Config(); cfg.StartGold = 2000;
            var s = new CaravanSession(cfg);
            Assert.IsFalse(s.BuyWagon(20f)); // not docked
            s.Dock(0);
            int cost = s.WagonCost;
            Assert.IsTrue(s.BuyWagon(20f));
            Assert.AreEqual(30f, s.CargoCapacity, 1e-4f);
            Assert.AreEqual(2000 - cost, s.Gold);
            Assert.Greater(s.WagonCost, cost);
            Assert.IsTrue(s.BuyArmor());
            Assert.AreEqual(1, s.ArmoredWagons);
        }

        [Test]
        public void Clock_EndsSession_AndEventsFire()
        {
            var s = new CaravanSession(Config(events: true, passengers: true));
            int fired = 0;
            s.EventFired += _ => fired++;
            for (int i = 0; i < 2000 && !s.IsOver; i++) s.Tick(0.1f);
            Assert.IsTrue(s.IsOver);
            Assert.Greater(fired, 0);
            Assert.AreEqual(0f, s.TimeLeft);
        }
    }

    public class AdvisorTests
    {
        private static CaravanSession Session(float day = 300f) => new CaravanSession(new SessionConfig
        {
            Cargo = new[] { new CargoType { Name = "Coal", BasePrice = 10, Weight = 2f }, new CargoType { Name = "Spice", BasePrice = 40, Weight = 1f } },
            Stations = new[]
            {
                new StationConfig { Name = "A", Produces = new[] { 0 }, Demands = new[] { 1 } },
                new StationConfig { Name = "B", Produces = new[] { 1 }, Demands = new[] { 0 } },
            },
            StartGold = 100, CargoCapacity = 10f, RandomEvents = false, SpawnPassengers = false, DayLength = day,
        });

        [Test]
        public void FollowingTheAdvice_BuysDrivesAndSells()
        {
            var s = Session();
            s.Dock(0);
            Assert.AreEqual((int)AdviceKind.Buy, (int)Advisor.AtStation(s, false, false).Kind);
            s.AutoLoad();

            var go = Advisor.AtStation(s, false, false);
            Assert.AreEqual((int)AdviceKind.DepartWithCargo, (int)go.Kind);
            Assert.AreEqual(1, go.Station); // B wants coal
            s.Undock();

            Assert.AreEqual((int)AdviceKind.StartDriving, (int)Advisor.OnTheLine(s, 0f, 1, 60f).Kind);
            Assert.AreEqual((int)AdviceKind.Deliver, (int)Advisor.OnTheLine(s, 10f, 1, 60f).Kind);
            Assert.AreEqual((int)AdviceKind.Brake, (int)Advisor.OnTheLine(s, 10f, 1, 15f).Kind);

            s.Dock(1);
            var sell = Advisor.AtStation(s, false, false);
            Assert.AreEqual((int)AdviceKind.Sell, (int)sell.Kind);
            Assert.AreEqual(0, sell.Cargo);
        }

        [Test]
        public void LostWagons_AndLastSeconds_ComeFirst()
        {
            var s = Session(50f);
            s.Dock(0); s.Buy(0, 4); s.Tick(20f);
            Assert.AreEqual((int)AdviceKind.SellEverything, (int)Advisor.AtStation(s, false, true).Kind);
            s.Undock(); s.CutWagons(5f);
            Assert.AreEqual((int)AdviceKind.BackUp, (int)Advisor.OnTheLine(s, 10f, 1, 10f).Kind);
        }
    }

    public class PlatformQueueTests
    {
        [Test]
        public void ImpatientPassengers_AreSkipped()
        {
            var q = new PlatformQueue();
            q.Arrive(new Passenger { Id = 1, Patience = 1f });
            q.Arrive(new Passenger { Id = 2, Patience = 10f });
            q.Tick(2f);
            Assert.AreEqual(1, q.CountActive());
            Assert.IsTrue(q.TryBoard(out var p));
            Assert.AreEqual(2, p.Id);
        }

        [Test]
        public void CopyLine_MatchesRealBoardingOrder()
        {
            var q = new PlatformQueue();
            int[] ranks = { 2, 0, 1, 0, 2 };
            for (int i = 0; i < 10; i++)
            {
                bool vip = i % 2 == 1;
                q.Arrive(new Passenger { Id = i, IsVip = vip, VipRank = vip ? ranks[i / 2] : 0, Patience = i == 4 ? 1f : 10f });
            }
            q.Tick(2f); // passenger 4 gives up

            var line = new Passenger[16];
            int count = q.CopyLine(line);
            Assert.AreEqual(9, count);
            Assert.AreEqual(9, q.CountActive()); // looking does not change the line
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(q.TryBoard(out var p));
                Assert.AreSame(line[i], p);
            }
        }
    }
}
