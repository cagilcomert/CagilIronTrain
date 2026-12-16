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
        public void Raid_ArmorReducesLoss_DockedIsSafe()
        {
            var plain = new CaravanSession(Config());
            plain.Dock(0); plain.Buy(0, 5);
            plain.DebugRaid(); // docked: militia
            Assert.AreEqual(5, plain.Held(0));
            plain.Undock(); plain.DebugRaid();

            var cfg = Config(); cfg.ArmoredWagons = 2;
            var armored = new CaravanSession(cfg);
            armored.Dock(0); armored.Buy(0, 5); armored.Undock(); armored.DebugRaid();

            Assert.Less(plain.Held(0), 5);
            Assert.Greater(armored.Held(0), plain.Held(0) - 1);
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
    }
}
