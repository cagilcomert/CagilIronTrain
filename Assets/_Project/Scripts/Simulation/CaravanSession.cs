using System;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public struct CargoType
    {
        public string Name;
        public int BasePrice;
        public float Weight;
        public int Rarity;
    }

    public sealed class StationConfig
    {
        public string Name;
        public int[] Produces = Array.Empty<int>(); // sold cheap here
        public int[] Demands = Array.Empty<int>();  // bought expensive here
    }

    public sealed class SessionConfig
    {
        public CargoType[] Cargo;
        public StationConfig[] Stations;
        public float DayLength = 300f;
        public int StartGold = 250;
        public int GoalGold = 4000;
        public int Seats = 12;
        public float CargoCapacity = 100f;
        public int ArmoredWagons;
        public int Seed = 1234;
        public bool RandomEvents = true;
        public bool SpawnPassengers = true;
    }

    public struct DockReport
    {
        public int Delivered;
        public int Fares;
        public int Boarded;
    }

    /// <summary>
    /// One run of Iron Caravan as plain C#: clock, gold, cargo hold, passengers, prices and world events.
    /// The Unity layer only feeds it time and docking, then draws what it says. Tick allocates nothing
    /// in the steady state (passengers come from a pool; events are rare).
    /// </summary>
    public sealed class CaravanSession
    {
        public const float DockedPriceDrift = 0.15f;
        private const float PassengerInterval = 4.5f;
        private const int MaxWaitingPerStation = 8;
        private const float StormSeconds = 25f;
        private const float BoomSeconds = 60f;
        private const float BanditWarningSeconds = 10f;
        private const float BanditLossFraction = 0.3f;

        private readonly SessionConfig _cfg;
        private readonly Random _rng;
        private readonly PlatformQueue[] _platforms;
        private readonly int[] _held;
        private readonly float[] _pricePhase;
        private readonly Passenger[] _onboard;
        private readonly ArrayStack<Passenger> _passengerPool = new ArrayStack<Passenger>(32);
        private readonly EventScheduler _scheduler = new EventScheduler(16);
        private readonly MarketBoard _autoBoard;
        private readonly CargoLot[] _autoPicks;

        private int _onboardCount;
        private int _nextPassengerId;
        private float _spawnTimer;
        private int _boostStation = -1, _boostCargo = -1;
        private float _boostTimeLeft;

        public event Action<string> Telegraph;
        public event Action<WorldEventKind> EventFired;

        public CaravanSession(SessionConfig config)
        {
            _cfg = config ?? throw new ArgumentNullException(nameof(config));
            if (config.Cargo == null || config.Cargo.Length == 0) throw new ArgumentException("No cargo types.");
            if (config.Stations == null || config.Stations.Length < 2) throw new ArgumentException("Need two stations or more.");

            _rng = new Random(config.Seed);
            int stations = config.Stations.Length, cargo = config.Cargo.Length;
            _platforms = new PlatformQueue[stations];
            for (int i = 0; i < stations; i++) _platforms[i] = new PlatformQueue(MaxWaitingPerStation * 2);
            _held = new int[cargo];
            _pricePhase = new float[stations * cargo];
            for (int i = 0; i < _pricePhase.Length; i++) _pricePhase[i] = (float)(_rng.NextDouble() * Math.PI * 2.0);
            _onboard = new Passenger[Math.Max(0, config.Seats)];
            _autoBoard = new MarketBoard(cargo);
            _autoPicks = new CargoLot[cargo];

            Gold = config.StartGold;
            TimeLeft = config.DayLength;
            DockedStation = -1;
            _spawnTimer = 1f;

            if (config.RandomEvents)
            {
                Schedule(WorldEventKind.VipArrival, Range(20f, 30f));
                Schedule(WorldEventKind.MarketBoom, Range(30f, 45f));
                Schedule(WorldEventKind.SaltStorm, Range(50f, 75f));
                Schedule(WorldEventKind.BanditWarning, Range(70f, 95f));
            }
        }

        // ---- State ----------------------------------------------------------------------------
        public int Gold { get; private set; }
        public int GoalGold => _cfg.GoalGold;
        public float DayLength => _cfg.DayLength;
        public float TimeLeft { get; private set; }
        public double Elapsed { get; private set; }
        public bool IsOver => TimeLeft <= 0f;
        public bool GoalReached => Gold >= _cfg.GoalGold;

        public int StationCount => _cfg.Stations.Length;
        public int CargoTypeCount => _cfg.Cargo.Length;
        public int DockedStation { get; private set; }
        public bool IsDocked => DockedStation >= 0;

        public float CargoCapacity => _cfg.CargoCapacity;
        public float CargoWeight { get; private set; }
        public float CargoSpace => Math.Max(0f, _cfg.CargoCapacity - CargoWeight);
        public int Seats => _onboard.Length;
        public int Onboard => _onboardCount;

        public float StormTimeLeft { get; private set; }
        public float SpeedFactor => StormTimeLeft > 0f ? 0.55f : 1f;
        public bool BanditsIncoming { get; private set; }
        public float BanditEta { get; private set; }
        public int BoostStation => _boostTimeLeft > 0f ? _boostStation : -1;
        public int BoostCargo => _boostTimeLeft > 0f ? _boostCargo : -1;

        // Run statistics for the end screen.
        public int PassengersDelivered { get; private set; }
        public int FaresEarned { get; private set; }
        public int TradeProfit { get; private set; }
        public int CratesLost { get; private set; }

        public string StationName(int station) => _cfg.Stations[station].Name;
        public CargoType Cargo(int cargo) => _cfg.Cargo[cargo];
        public int Held(int cargo) => _held[cargo];
        public int WaitingAt(int station) => _platforms[station].CountActive();

        public int PassengersFor(int station)
        {
            int n = 0;
            for (int i = 0; i < _onboardCount; i++) if (_onboard[i].DestinationStation == station) n++;
            return n;
        }

        // ---- Clock ----------------------------------------------------------------------------
        public void Tick(float deltaTime)
        {
            if (IsOver || deltaTime <= 0f) return;

            Elapsed += deltaTime;
            TimeLeft = Math.Max(0f, TimeLeft - deltaTime);
            if (StormTimeLeft > 0f) StormTimeLeft = Math.Max(0f, StormTimeLeft - deltaTime);
            if (_boostTimeLeft > 0f) _boostTimeLeft = Math.Max(0f, _boostTimeLeft - deltaTime);
            if (BanditsIncoming) BanditEta = Math.Max(0f, BanditEta - deltaTime);

            for (int i = 0; i < _platforms.Length; i++) _platforms[i].Tick(deltaTime);

            if (_cfg.SpawnPassengers)
            {
                _spawnTimer -= deltaTime;
                if (_spawnTimer <= 0f)
                {
                    _spawnTimer = Range(PassengerInterval * 0.6f, PassengerInterval * 1.4f);
                    SpawnPassenger(_rng.Next(StationCount), _rng.NextDouble() < 0.1);
                }
            }

            while (_scheduler.TryPopDue(Elapsed, out var e)) Handle(e);
        }

        // ---- Prices ---------------------------------------------------------------------------
        public int BuyPrice(int station, int cargo) => Price(station, cargo, true);
        public int SellPrice(int station, int cargo) => Price(station, cargo, false);

        public bool Produces(int station, int cargo) => Contains(_cfg.Stations[station].Produces, cargo);
        public bool Demands(int station, int cargo) => Contains(_cfg.Stations[station].Demands, cargo);

        private int Price(int station, int cargo, bool buying)
        {
            float mod;
            if (Produces(station, cargo)) mod = buying ? 0.6f : 0.5f;
            else if (Demands(station, cargo)) mod = buying ? 1.5f : 1.7f;
            else mod = buying ? 1.05f : 0.85f;

            float phase = _pricePhase[station * CargoTypeCount + cargo];
            float drift = 1f + DockedPriceDrift * (float)Math.Sin(Elapsed * 0.05 + phase);
            if (!buying && _boostTimeLeft > 0f && station == _boostStation && cargo == _boostCargo) mod *= 2f;

            return Math.Max(1, (int)Math.Round(_cfg.Cargo[cargo].BasePrice * mod * drift));
        }

        // ---- Trading (only while docked) ------------------------------------------------------
        /// <summary>Buys up to <paramref name="quantity"/> crates; limited by gold and space. Returns crates bought.</summary>
        public int Buy(int cargo, int quantity)
        {
            if (!IsDocked || quantity <= 0) return 0;
            int price = BuyPrice(DockedStation, cargo);
            float weight = _cfg.Cargo[cargo].Weight;
            int afford = Gold / price;
            int fit = weight <= 0f ? quantity : (int)((CargoSpace + 1e-4f) / weight);
            int n = Math.Min(quantity, Math.Min(afford, fit));
            if (n <= 0) return 0;

            Gold -= n * price;
            TradeProfit -= n * price;
            _held[cargo] += n;
            CargoWeight += n * weight;
            return n;
        }

        /// <summary>Sells up to <paramref name="quantity"/> crates. Returns crates sold.</summary>
        public int Sell(int cargo, int quantity)
        {
            if (!IsDocked || quantity <= 0) return 0;
            int n = Math.Min(quantity, _held[cargo]);
            if (n <= 0) return 0;

            int earned = n * SellPrice(DockedStation, cargo);
            Gold += earned;
            TradeProfit += earned;
            RemoveCrates(cargo, n);
            return n;
        }

        public int SellAll()
        {
            int sold = 0;
            for (int c = 0; c < _held.Length; c++) sold += Sell(c, _held[c]);
            return sold;
        }

        /// <summary>Lists this station's offers on a market board (price = buy price here).</summary>
        public void FillMarket(int station, MarketBoard board)
        {
            board.Clear();
            for (int c = 0; c < CargoTypeCount; c++)
            {
                var t = _cfg.Cargo[c];
                board.Add(new CargoLot { CargoId = c, Name = t.Name, Price = BuyPrice(station, c), Weight = t.Weight, Rarity = t.Rarity });
            }
        }

        /// <summary>
        /// Greedy auto-load: ranks cargo by expected profit per ton (best sale elsewhere minus price here),
        /// then buys as much as fits, best first. Returns crates bought.
        /// </summary>
        public int AutoLoad()
        {
            if (!IsDocked) return 0;
            int here = DockedStation;
            _autoBoard.Clear();
            for (int c = 0; c < CargoTypeCount; c++)
            {
                int best = 0;
                for (int s = 0; s < StationCount; s++)
                    if (s != here) best = Math.Max(best, SellPrice(s, c));
                int profit = best - BuyPrice(here, c);
                if (profit <= 0) continue;
                var t = _cfg.Cargo[c];
                _autoBoard.Add(new CargoLot { CargoId = c, Name = t.Name, Price = profit, Weight = t.Weight, Rarity = t.Rarity });
            }

            int picks = _autoBoard.AutoLoad(float.MaxValue, _autoPicks);
            int bought = 0;
            for (int i = 0; i < picks; i++) bought += Buy(_autoPicks[i].CargoId, int.MaxValue);
            return bought;
        }

        // ---- Upgrades (only while docked) -----------------------------------------------------
        public int ArmoredWagons => _cfg.ArmoredWagons;
        public int WagonsBought { get; private set; }
        public int WagonCost => 350 + 200 * WagonsBought;
        public int ArmorCost => 300 + 250 * _cfg.ArmoredWagons;

        /// <summary>Pays for an extra cargo wagon; the caller adds the visual wagon.</summary>
        public bool BuyWagon(float capacity)
        {
            if (!TrySpend(WagonCost)) return false;
            WagonsBought++;
            _cfg.CargoCapacity += capacity;
            return true;
        }

        public bool BuyArmor()
        {
            if (!TrySpend(ArmorCost)) return false;
            _cfg.ArmoredWagons++;
            return true;
        }

        private bool TrySpend(int cost)
        {
            if (!IsDocked || Gold < cost) return false;
            Gold -= cost;
            return true;
        }

        // ---- Docking & passengers -------------------------------------------------------------
        public DockReport Dock(int station)
        {
            if ((uint)station >= (uint)StationCount) throw new ArgumentOutOfRangeException(nameof(station));
            DockedStation = station;

            var report = new DockReport();
            int write = 0;
            for (int i = 0; i < _onboardCount; i++)
            {
                var p = _onboard[i];
                if (p.DestinationStation == station)
                {
                    int fare = Fare(p);
                    report.Delivered++;
                    report.Fares += fare;
                    _passengerPool.Push(p);
                }
                else _onboard[write++] = p;
            }
            for (int i = write; i < _onboardCount; i++) _onboard[i] = null;
            _onboardCount = write;

            Gold += report.Fares;
            FaresEarned += report.Fares;
            PassengersDelivered += report.Delivered;
            report.Boarded = BoardWaiting();
            return report;
        }

        /// <summary>Boards waiting passengers (VIPs first) until the seats are full.</summary>
        public int BoardWaiting()
        {
            if (!IsDocked) return 0;
            int boarded = 0;
            var platform = _platforms[DockedStation];
            while (_onboardCount < _onboard.Length && platform.TryBoard(out var p))
            {
                _onboard[_onboardCount++] = p;
                boarded++;
            }
            return boarded;
        }

        public void Undock() => DockedStation = -1;

        public int Fare(Passenger p)
        {
            int stops = (p.DestinationStation - p.OriginStation + StationCount) % StationCount;
            int fare = 15 + 12 * stops;
            return p.IsVip ? fare * 3 : fare;
        }

        public Passenger SpawnPassenger(int origin, bool vip)
        {
            if (_platforms[origin].CountActive() >= MaxWaitingPerStation && !vip) return null;

            var p = _passengerPool.TryPop(out var pooled) ? pooled : new Passenger();
            p.Id = ++_nextPassengerId;
            p.OriginStation = origin;
            p.DestinationStation = (origin + 1 + _rng.Next(StationCount - 1)) % StationCount;
            p.IsVip = vip;
            p.VipRank = vip ? _rng.Next(3) : 0;
            p.Patience = vip ? 75f : Range(70f, 110f);
            p.Cancelled = false;
            _platforms[origin].Arrive(p);
            return p;
        }

        // ---- World events ---------------------------------------------------------------------
        private void Handle(ScheduledEvent e)
        {
            switch (e.Kind)
            {
                case WorldEventKind.SaltStorm:
                    StormTimeLeft = StormSeconds;
                    Say("SALT STORM on the plains! Top speed cut for " + (int)StormSeconds + " s.");
                    Schedule(WorldEventKind.SaltStorm, Range(60f, 90f));
                    break;

                case WorldEventKind.BanditWarning:
                    BanditsIncoming = true;
                    BanditEta = BanditWarningSeconds;
                    Say("BANDITS sighted near the line! Reach a station within " + (int)BanditWarningSeconds + " s.");
                    Schedule(WorldEventKind.BanditWave, BanditWarningSeconds);
                    break;

                case WorldEventKind.BanditWave:
                    BanditsIncoming = false;
                    Raid();
                    Schedule(WorldEventKind.BanditWarning, Range(55f, 80f));
                    break;

                case WorldEventKind.VipArrival:
                {
                    int s = _rng.Next(StationCount);
                    SpawnPassenger(s, true);
                    Say("The GOVERNOR awaits at " + StationName(s) + ". Triple fare!");
                    Schedule(WorldEventKind.VipArrival, Range(40f, 60f));
                    break;
                }

                case WorldEventKind.MarketBoom:
                {
                    int s = _rng.Next(StationCount);
                    var wants = _cfg.Stations[s].Demands;
                    int c = wants.Length > 0 ? wants[_rng.Next(wants.Length)] : _rng.Next(CargoTypeCount);
                    _boostStation = s;
                    _boostCargo = c;
                    _boostTimeLeft = BoomSeconds;
                    Say("BOOM: " + StationName(s) + " pays double for " + _cfg.Cargo[c].Name + " for " + (int)BoomSeconds + " s!");
                    Schedule(WorldEventKind.MarketBoom, Range(45f, 70f));
                    break;
                }
            }

            EventFired?.Invoke(e.Kind);
        }

        private void Raid()
        {
            if (IsDocked)
            {
                Say("Station militia drove the bandits off. Cargo safe.");
                return;
            }

            float fraction = BanditLossFraction / (1 + _cfg.ArmoredWagons);
            int lost = 0;
            for (int c = 0; c < _held.Length; c++)
            {
                int n = (int)Math.Ceiling(_held[c] * fraction);
                if (n <= 0) continue;
                RemoveCrates(c, n);
                lost += n;
            }
            CratesLost += lost;
            Say(lost > 0 ? "RAID! Bandits made off with " + lost + " crates." : "Bandits found empty wagons and rode off.");
        }

        /// <summary>Forces a raid now. Used by tests and debug tools.</summary>
        public void DebugRaid() => Raid();

        private void RemoveCrates(int cargo, int n)
        {
            _held[cargo] -= n;
            CargoWeight = Math.Max(0f, CargoWeight - n * _cfg.Cargo[cargo].Weight);
        }

        private void Schedule(WorldEventKind kind, float delay) =>
            _scheduler.Schedule(new ScheduledEvent { Kind = kind, Time = Elapsed + delay });

        private void Say(string message) => Telegraph?.Invoke(message);

        private float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

        private static bool Contains(int[] values, int value)
        {
            for (int i = 0; i < values.Length; i++) if (values[i] == value) return true;
            return false;
        }
    }
}
