using System;
using System.Collections.Generic;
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
        public int PlatformCapacity = 8;
    }

    /// <summary>Seconds, picked at random between Min and Max.</summary>
    public struct TimeRange
    {
        public float Min, Max;
        public TimeRange(float min, float max) { Min = min; Max = max; }
    }

    /// <summary>When world events happen and how long they last. The game fills this from the RunSettings asset.</summary>
    public sealed class EventTimings
    {
        public float StormSeconds = 40f, BoomSeconds = 60f, BanditWarningSeconds = 10f, LootSeconds = 45f;
        public TimeRange FirstVip = new TimeRange(20f, 30f), NextVip = new TimeRange(40f, 60f);
        public TimeRange FirstBoom = new TimeRange(30f, 45f), NextBoom = new TimeRange(45f, 70f);
        public TimeRange FirstStorm = new TimeRange(50f, 75f), NextStorm = new TimeRange(60f, 90f);
        public TimeRange FirstBandits = new TimeRange(70f, 95f), NextBandits = new TimeRange(55f, 80f);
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
        public string[] StormLines; // names of the lines a storm can hit; null = it covers the whole map
        public EventTimings Timings = new EventTimings();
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

    /// <summary>One buy-here, sell-there deal.</summary>
    public struct Trade
    {
        public int From, To, Cargo;
        public int Profit;        // per crate
        public float ProfitPerTon;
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
        private static readonly IComparer<Trade> ByProfitPerTon = new TradeComparer();

        private readonly SessionConfig _cfg;
        private readonly Random _rng;
        private readonly PlatformQueue[] _platforms;
        private readonly int[] _held;
        private readonly int[] _cutHeld; // crates on the wagons the bandits cut off
        private readonly Trade[] _trades;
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
            for (int i = 0; i < stations; i++) _platforms[i] = new PlatformQueue(16);
            _held = new int[cargo];
            _cutHeld = new int[cargo];
            _trades = new Trade[stations * (stations - 1) * cargo];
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
                Schedule(WorldEventKind.VipArrival, Range(config.Timings.FirstVip));
                Schedule(WorldEventKind.MarketBoom, Range(config.Timings.FirstBoom));
                Schedule(WorldEventKind.SaltStorm, Range(config.Timings.FirstStorm));
                Schedule(WorldEventKind.BanditWarning, Range(config.Timings.FirstBandits));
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
        /// <summary>Index into SessionConfig.StormLines, or -1 when the storm covers everything.</summary>
        public int StormLine { get; private set; } = -1;
        public bool StormOn(int line) => StormTimeLeft > 0f && (StormLine < 0 || StormLine == line);
        public bool BanditsIncoming { get; private set; }
        public float BanditEta { get; private set; }
        public int BoostStation => _boostTimeLeft > 0f ? _boostStation : -1;
        public int BoostCargo => _boostTimeLeft > 0f ? _boostCargo : -1;

        /// <summary>Capacity of the wagons left on the line after a raid; 0 = the train is whole.</summary>
        public float CutCapacity { get; private set; }
        public bool HasCutWagons => CutCapacity > 0f;
        public int CutCrates { get; private set; }
        public float LootTimeLeft { get; private set; }

        // Run statistics for the end screen.
        public int PassengersDelivered { get; private set; }
        public int FaresEarned { get; private set; }
        public int TradeProfit { get; private set; }
        public int CratesLost { get; private set; }

        public string StationName(int station) => _cfg.Stations[station].Name;
        public CargoType Cargo(int cargo) => _cfg.Cargo[cargo];
        public int Held(int cargo) => _held[cargo];
        public int WaitingAt(int station) => _platforms[station].CountActive();

        /// <summary>The platform line in boarding order, for drawing. Returns the count.</summary>
        public int CopyWaiting(int station, Passenger[] into) => _platforms[station].CopyLine(into);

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

            if (LootTimeLeft > 0f)
            {
                LootTimeLeft = Math.Max(0f, LootTimeLeft - deltaTime);
                if (LootTimeLeft <= 0f) LootCutWagons();
            }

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

        /// <summary>
        /// The most profitable deals on the map right now, best first. Heap-based partial sort:
        /// O(n log k) over every station pair and cargo, no need to sort them all. Returns how many were written.
        /// </summary>
        public int TopTrades(int k, Trade[] result)
        {
            int n = 0;
            for (int from = 0; from < StationCount; from++)
                for (int to = 0; to < StationCount; to++)
                {
                    if (from == to) continue;
                    for (int c = 0; c < CargoTypeCount; c++)
                    {
                        int profit = SellPrice(to, c) - BuyPrice(from, c);
                        if (profit <= 0) continue;
                        _trades[n++] = new Trade { From = from, To = to, Cargo = c, Profit = profit, ProfitPerTon = profit / Math.Max(0.1f, _cfg.Cargo[c].Weight) };
                    }
                }
            return Sorting.TopK(_trades, n, k, ByProfitPerTon, result);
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

        /// <summary>Pays for an armored wagon; the caller couples it into the train.</summary>
        public bool BuyArmor(float capacity = 0f)
        {
            if (!TrySpend(ArmorCost)) return false;
            _cfg.ArmoredWagons++;
            _cfg.CargoCapacity += capacity;
            return true;
        }

        private bool TrySpend(int cost)
        {
            if (!IsDocked || Gold < cost) return false;
            Gold -= cost;
            return true;
        }

        // ---- Docking & passengers -------------------------------------------------------------
        /// <summary>
        /// Stops at a station: arriving passengers pay and leave. With <paramref name="boardNow"/> the platform boards
        /// at once; without it the caller boards one by one through <see cref="TryBoardNext"/>.
        /// </summary>
        public DockReport Dock(int station, bool boardNow = true)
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
            if (boardNow) report.Boarded = BoardWaiting();
            return report;
        }

        /// <summary>Boards waiting passengers (VIPs first) until the seats are full.</summary>
        public int BoardWaiting()
        {
            int boarded = 0;
            while (TryBoardNext(out _)) boarded++;
            return boarded;
        }

        /// <summary>Boards the next passenger in line. False when not docked, full, or nobody is waiting.</summary>
        public bool TryBoardNext(out Passenger passenger)
        {
            passenger = null;
            if (!IsDocked || _onboardCount >= _onboard.Length) return false;
            if (!_platforms[DockedStation].TryBoard(out passenger)) return false;
            _onboard[_onboardCount++] = passenger;
            return true;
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
            if (_platforms[origin].CountActive() >= _cfg.Stations[origin].PlatformCapacity && !vip) return null;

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
                    StormTimeLeft = _cfg.Timings.StormSeconds;
                    bool local = _cfg.StormLines != null && _cfg.StormLines.Length > 0;
                    StormLine = local ? _rng.Next(_cfg.StormLines.Length) : -1;
                    Say("SALT STORM " + (local ? "on the " + _cfg.StormLines[StormLine] + " line" : "on the plains") + "! Trains there are slow for " + (int)_cfg.Timings.StormSeconds + " s. Map: [M]");
                    Schedule(WorldEventKind.SaltStorm, Range(_cfg.Timings.NextStorm));
                    break;

                case WorldEventKind.BanditWarning:
                    BanditsIncoming = true;
                    BanditEta = _cfg.Timings.BanditWarningSeconds;
                    Say("BANDITS sighted near the line! Reach a station within " + (int)_cfg.Timings.BanditWarningSeconds + " s.");
                    Schedule(WorldEventKind.BanditWave, _cfg.Timings.BanditWarningSeconds);
                    break;

                case WorldEventKind.BanditWave:
                    BanditsIncoming = false;
                    if (IsDocked) Say("Station militia drove the bandits off."); // on the open line the train view decides what is cut
                    Schedule(WorldEventKind.BanditWarning, Range(_cfg.Timings.NextBandits));
                    break;

                case WorldEventKind.VipArrival:
                {
                    int s = _rng.Next(StationCount);
                    SpawnPassenger(s, true);
                    Say("The GOVERNOR awaits at " + StationName(s) + ". Triple fare!");
                    Schedule(WorldEventKind.VipArrival, Range(_cfg.Timings.NextVip));
                    break;
                }

                case WorldEventKind.MarketBoom:
                {
                    int s = _rng.Next(StationCount);
                    var wants = _cfg.Stations[s].Demands;
                    int c = wants.Length > 0 ? wants[_rng.Next(wants.Length)] : _rng.Next(CargoTypeCount);
                    _boostStation = s;
                    _boostCargo = c;
                    _boostTimeLeft = _cfg.Timings.BoomSeconds;
                    Say("BOOM: " + StationName(s) + " pays double for " + _cfg.Cargo[c].Name + " for " + (int)_cfg.Timings.BoomSeconds + " s!");
                    Schedule(WorldEventKind.MarketBoom, Range(_cfg.Timings.NextBoom));
                    break;
                }
            }

            EventFired?.Invoke(e.Kind);
        }

        /// <summary>
        /// Bandits cut off wagons with this much capacity. Their share of the crates stays on them until
        /// <see cref="RecoupleWagons"/>, or is lost when the loot timer runs out.
        /// </summary>
        public void CutWagons(float capacity)
        {
            if (HasCutWagons || capacity <= 0f) return;
            float share = Math.Min(1f, capacity / Math.Max(1f, _cfg.CargoCapacity));
            for (int c = 0; c < _held.Length; c++)
            {
                int n = (int)Math.Round(_held[c] * share);
                _cutHeld[c] = n;
                CutCrates += n;
                RemoveCrates(c, n);
            }
            CutCapacity = capacity;
            _cfg.CargoCapacity -= capacity;
            LootTimeLeft = _cfg.Timings.LootSeconds;
            Say("BANDITS cut your train! " + CutCrates + " crates are on the lost wagons. Back up with [S] or rewind with [R].");
        }

        /// <summary>The lost wagons are back on the train, with whatever is still on them. Returns the crates saved.</summary>
        public int RecoupleWagons()
        {
            if (!HasCutWagons) return 0;
            int saved = CutCrates;
            for (int c = 0; c < _held.Length; c++)
            {
                _held[c] += _cutHeld[c];
                CargoWeight += _cutHeld[c] * _cfg.Cargo[c].Weight;
                _cutHeld[c] = 0;
            }
            _cfg.CargoCapacity += CutCapacity;
            CutCapacity = 0f;
            CutCrates = 0;
            LootTimeLeft = 0f;
            Say("Wagons recoupled. " + saved + " crates are back on board.");
            return saved;
        }

        private void LootCutWagons()
        {
            for (int c = 0; c < _cutHeld.Length; c++) _cutHeld[c] = 0;
            CratesLost += CutCrates;
            Say("Bandits emptied the lost wagons: " + CutCrates + " crates gone. The wagons still wait on the line.");
            CutCrates = 0;
        }

        private void RemoveCrates(int cargo, int n)
        {
            _held[cargo] -= n;
            CargoWeight = Math.Max(0f, CargoWeight - n * _cfg.Cargo[cargo].Weight);
        }

        private void Schedule(WorldEventKind kind, float delay) =>
            _scheduler.Schedule(new ScheduledEvent { Kind = kind, Time = Elapsed + delay });

        private void Say(string message) => Telegraph?.Invoke(message);

        private float Range(in TimeRange range) => Range(range.Min, range.Max);
        private float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

        private static bool Contains(int[] values, int value)
        {
            for (int i = 0; i < values.Length; i++) if (values[i] == value) return true;
            return false;
        }

        private sealed class TradeComparer : IComparer<Trade>
        {
            public int Compare(Trade x, Trade y) => x.ProfitPerTon.CompareTo(y.ProfitPerTon);
        }
    }
}
