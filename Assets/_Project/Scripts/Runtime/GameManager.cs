using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Owns one run: menu -> playing <-> docked -> sundown. Feeds time and docking into the pure
    /// CaravanSession, then pushes its state to the train, weather and UI. All rules live in the session.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class GameManager : MonoBehaviour
    {
        /// <summary>Branch that stays closed until the canyon puzzle is solved.</summary>
        public const int CanyonBranch = 1;

        public enum State { Menu, Playing, Docked, Paused, GameOver }

        [Header("Scene")]
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private LocomotiveFx locomotiveFx;
        [SerializeField] private TrainFollowView train;
        [SerializeField] private TrackPath track;
        [SerializeField] private TimeCompassRecorder compass;
        [SerializeField] private BanditRaid bandits;
        [SerializeField] private TelegraphFeed telegraph;
        [SerializeField] private ChaseCamera cameraRig;
        [SerializeField] private GameUI ui;
        [SerializeField] private StationMarker[] stations;
        [SerializeField] private CargoDefinition[] cargo;

        [Header("Run")]
        [Tooltip("Balance numbers. The run fields below are only used when this is empty.")]
        [SerializeField] private RunSettings settings;
        [SerializeField, Min(30f)] private float dayLength = 300f;
        [SerializeField, Min(0)] private int startGold = 300;
        [SerializeField, Min(1)] private int goalGold = 3000;
        [SerializeField, Min(1)] private int seats = 12;
        [SerializeField, Min(1f)] private float dockRange = 7f;
        [SerializeField, Min(0.1f)] private float dockSpeed = 1.2f;

        [Header("Boarding")]
        [SerializeField, Min(0.05f)] private float boardInterval = 0.6f;

        [Header("Weather")]
        [SerializeField] private Light sun;
        [SerializeField] private Color clearFog = new Color(0.78f, 0.84f, 0.9f);
        [SerializeField] private Color stormFog = new Color(0.82f, 0.74f, 0.6f);
        [SerializeField] private float clearFogDensity = 0.0035f;
        [SerializeField] private float stormFogDensity = 0.028f;

        private State _state = State.Menu;
        private State _resumeState;
        private int _ignoreStation = -1;
        private float _sunIntensity = 1f;
        private float _storm01;
        private float _visualTimer;
        private float _wagonMass;
        private bool[] _wantBranch;
        private bool[] _branchOpen;
        private int _stormLine = -1;
        private bool _boarding;
        private float _boardTimer;
        private DockReport _report;
        private ChaseCamera.Mode _drivingView = ChaseCamera.Mode.Chase;
        private readonly Passenger[] _line = new Passenger[PlatformView.MaxFigures];
        private Passenger[] _menuCrowd;

        public CaravanSession Session { get; private set; }
        public State Current => _state;
        public int DockedStation => Session != null ? Session.DockedStation : -1;
        /// <summary>True while passengers walk onto the train, before the market opens.</summary>
        public bool IsBoarding => _boarding;
        public int NextStation { get; private set; } = -1;
        public float NextStationDistance { get; private set; }
        public bool TooFastToDock { get; private set; }

        // ---- Map ------------------------------------------------------------------------------
        public RailMap Map { get; private set; }
        public TrackPath Track => track;
        public CanyonPuzzle Canyon { get; private set; } = new CanyonPuzzle();
        /// <summary>Station the player picked on the map, or -1.</summary>
        public int Target { get; private set; } = -1;
        public int CurrentLine { get; private set; }
        /// <summary>Next switch ahead of the train, or -1.</summary>
        public int NextSwitch { get; private set; } = -1;
        public bool SwitchSetToBranch(int branch) => _wantBranch[branch];
        public bool IsBranchOpen(int branch) => _branchOpen[branch];
        public bool CanyonOpen => track.BranchCount <= CanyonBranch || _branchOpen[CanyonBranch];
        public bool HasCanyon => track.BranchCount > CanyonBranch;
        public float TrainMainDistance => track.ToMain(locomotive.Distance, out _);
        public Vector3 TrainPosition => locomotive.transform.position;
        public Vector3 LostWagonPosition { get { track.Evaluate(train.LostDistance, out var p, out _); return p; } }
        public float FullSpeed => locomotive.FullSpeed;
        public float SpeedKmh => locomotive != null ? Mathf.Abs(locomotive.Speed) * 3.6f * 2.5f : 0f; // toy scale
        /// <summary>Metres per second, negative in reverse.</summary>
        public float Speed => locomotive != null ? locomotive.Speed : 0f;
        public float Throttle => locomotive != null ? locomotive.Throttle : 0f;
        public float CompassCharge => compass != null ? compass.Charge : 0f;
        public bool IsRewinding => compass != null && compass.IsRewinding;
        public TelegraphFeed Telegraph => telegraph;
        public TrainFollowView Train => train;
        public int GoalGold => settings != null ? settings.GoalGold : goalGold;
        public int StationCount => stations.Length;
        public StationMarker Station(int index) => stations[index];
        public CargoDefinition CargoDef(int index) => cargo[index];
        public int CargoCount => cargo != null ? cargo.Length : 0;

        private void Awake()
        {
            Application.targetFrameRate = 120;
            // One number format everywhere: $4,000 is four thousand on every computer.
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            if (track != null) track.Rebuild();
            for (int i = 0; i < stations.Length; i++)
            {
                float main = track.ClosestDistance(stations[i].transform.position);
                stations[i].MainDistance = main > track.MainLength - 0.5f ? 0f : main; // the loop's seam counts as its start
            }
            Map = new RailMap(track, stations);
            _wantBranch = new bool[track.BranchCount];
            _branchOpen = new bool[track.BranchCount];
            ResetSwitches();
            if (sun != null) _sunIntensity = sun.intensity;

            // Extras for the menu backdrop; negative ids never clash with session passengers.
            _menuCrowd = new Passenger[4];
            for (int i = 0; i < _menuCrowd.Length; i++) _menuCrowd[i] = new Passenger { Id = -1 - i, IsVip = i == 0 };

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            ApplyWeather(0f);
        }

        private void Start() => EnterMenu();

        private void OnEnable() { if (compass != null) compass.WagonsRestored += OnWagonsRestored; }
        private void OnDisable() { if (compass != null) compass.WagonsRestored -= OnWagonsRestored; }

        // ---- Flow -----------------------------------------------------------------------------
        public void EnterMenu()
        {
            Time.timeScale = 1f;
            Session = null;
            _boarding = false;
            ClearPlatforms();
            _state = State.Menu;
            locomotive.InputEnabled = false;
            if (bandits != null) bandits.Clear();
            ResetSwitches();
            locomotive.ResetTo(stations.Length > 0 ? stations[0].TrackDistance + 30f : 0f);
            train.ResetToStart();
            compass.ResetCompass();
            compass.AllowRewind = false;
            cameraRig.SetMode(ChaseCamera.Mode.Orbit, true);
            ApplyWeather(0f);
            RefreshStationVisuals();
            ui.ShowMenu();
        }

        public void StartRun()
        {
            Time.timeScale = 1f;
            if (bandits != null) bandits.Clear();
            Canyon = new CanyonPuzzle();
            ResetSwitches();
            train.ResetToStart();
            locomotive.ResetTo(stations[0].TrackDistance);
            train.SnapToLocomotive();
            compass.ResetCompass();

            _boarding = false;
            ClearPlatforms();
            Session = new CaravanSession(BuildConfig());
            Session.Telegraph += OnTelegraph;
            Session.EventFired += OnWorldEvent;
            _storm01 = 0f;

            _drivingView = ChaseCamera.Mode.Chase;
            cameraRig.SetMode(_drivingView, true);
            telegraph.Post("Contract: earn $" + GoalGold.ToString("N0") + " before sundown. Good luck, conductor.");
            Dock(0, silent: true);
        }

        public void Depart()
        {
            if (_state != State.Docked || _boarding) return;
            stations[Session.DockedStation].Platform.FinishBoarding();
            if (cameraRig.CurrentMode == ChaseCamera.Mode.Station) cameraRig.SetMode(_drivingView, true);
            _ignoreStation = Session.DockedStation;
            Session.Undock();
            _state = State.Playing;
            locomotive.InputEnabled = true;
            compass.AllowRewind = true;
            if (locomotiveFx != null) locomotiveFx.Whistle();
            ui.ShowHud();
        }

        public void TogglePause()
        {
            if (_state == State.Paused) Resume();
            else if (_state == State.Playing || _state == State.Docked)
            {
                _resumeState = _state;
                _state = State.Paused;
                Time.timeScale = 0f;
                ui.ShowPause();
            }
        }

        /// <summary>M: the game waits while the map is open.</summary>
        public void OpenMap()
        {
            if ((_state != State.Playing && _state != State.Docked) || _boarding) return;
            _resumeState = _state;
            _state = State.Paused;
            Time.timeScale = 0f;
            ui.ShowMap();
        }

        public void Resume()
        {
            if (_state != State.Paused) return;
            Time.timeScale = 1f;
            _state = _resumeState;
            if (_state == State.Docked && !_boarding) ui.ReopenMarket();
            else ui.ShowHud();
        }

        public void Restart()
        {
            Time.timeScale = 1f;
            StartRun();
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- Trading actions (called by the market UI) ----------------------------------------
        public bool BuyWagon()
        {
            if (_state != State.Docked || !train.CanAddWagon) return false;
            var next = train.NextUpgrade;
            if (!Session.BuyWagon(next.Capacity)) return false;
            train.AddUpgradeWagon();
            _wagonMass = train.WagonMass();
            telegraph.Post("New " + next.DisplayName + " coupled: +" + next.Capacity + " t of cargo space.");
            return true;
        }

        public bool BuyArmor()
        {
            var armored = train.ArmoredWagon;
            if (_state != State.Docked || armored == null || !train.HasRoom || !Session.BuyArmor(armored.Capacity)) return false;
            train.InsertArmoredWagon();
            _wagonMass = train.WagonMass();
            telegraph.Post("Armored wagon coupled mid-train. Bandits cannot cut the couplings on either side of it.");
            return true;
        }

        // ---- Frame ----------------------------------------------------------------------------
        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) OnEscape();
                if (keyboard.mKey.wasPressedThisFrame)
                {
                    if (ui.MapOpen) Resume();
                    else if (!ui.StationPanelOpen) OpenMap();
                }
                if (_state == State.Playing && NextSwitch >= 0)
                {
                    if (keyboard.aKey.wasPressedThisFrame) SetSwitch(NextSwitch, false);
                    if (keyboard.dKey.wasPressedThisFrame) SetSwitch(NextSwitch, true);
                }
                if (_boarding && _state == State.Docked && keyboard.eKey.wasPressedThisFrame) SkipBoarding();
                if (keyboard.cKey.wasPressedThisFrame && !_boarding && (_state == State.Playing || _state == State.Docked)) cameraRig.ToggleOverview();
                if (_state == State.Docked && !ui.StationPanelOpen && (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
                    Depart();
            }

            if (_state == State.Playing || _state == State.Docked)
            {
                Session.Tick(Time.deltaTime);
                float targetStorm = Session.StormOn(CurrentLine) ? 1f : 0f;
                _storm01 = Mathf.MoveTowards(_storm01, targetStorm, Time.deltaTime * 0.4f);
                ApplyWeather(_storm01);
                UpdateTrack();
                locomotive.SpeedFactor = Map.Network.SpeedOn(CurrentLine);
                UpdateLostWagons();
                locomotive.MassFactor = 1.25f / (1f + (Session.CargoWeight + _wagonMass * 0.5f) / 220f);

                if (_state == State.Playing)
                {
                    TrackStations();
                    if (_state == State.Playing && Session.IsOver) EndRun();
                }
                else if (Session.IsOver) EndRun();
                else BoardPassengers(Time.deltaTime);
            }

            _visualTimer -= Time.unscaledDeltaTime;
            if (_visualTimer <= 0f)
            {
                _visualTimer = 0.25f;
                RefreshStationVisuals();
            }
        }

        private void OnEscape()
        {
            switch (_state)
            {
                case State.Menu: ui.Back(); break;
                case State.Playing:
                case State.Paused: TogglePause(); break;
                case State.Docked:
                    if (ui.StationPanelOpen) ui.Back(); else TogglePause();
                    break;
            }
        }

        private void TrackStations()
        {
            float here = locomotive.Distance;
            int inZone = -1, next = -1;
            float bestAhead = float.MaxValue;

            for (int i = 0; i < stations.Length; i++)
            {
                if (!stations[i].Reachable) continue;
                float delta = track.Delta(here, stations[i].TrackDistance);
                bool zone = Mathf.Abs(delta) <= dockRange;
                if (zone) inZone = i;
                if (zone && i == _ignoreStation) continue; // the platform we are pulling out of

                float ahead = delta >= -dockRange ? Mathf.Max(0f, delta) : delta + track.Length;
                if (ahead < bestAhead) { bestAhead = ahead; next = i; }
            }

            NextStation = next;
            NextStationDistance = bestAhead;

            if (inZone != _ignoreStation) _ignoreStation = -1;
            bool canDock = inZone >= 0 && inZone != _ignoreStation && !compass.IsRewinding;
            TooFastToDock = canDock && Mathf.Abs(locomotive.Speed) > dockSpeed;
            if (canDock && !TooFastToDock) Dock(inZone, silent: false);
        }

        private void Dock(int station, bool silent)
        {
            _report = Session.Dock(station, boardNow: false);
            _state = State.Docked;
            TooFastToDock = false;
            locomotive.Stop();
            locomotive.InputEnabled = false;
            compass.AllowRewind = false;
            if (bandits != null && !bandits.IsLooting) bandits.Flee();
            if (station == Target) ClearTarget();

            // Someone is waiting and there is a free seat: show the boarding first, then open the market.
            _boardTimer = boardInterval;
            _boarding = !silent && Session.WaitingAt(station) > 0 && Session.Onboard < Session.Seats;
            if (!_boarding)
            {
                ui.ShowMarket(_report);
                return;
            }

            _drivingView = cameraRig.CurrentMode;
            var platform = stations[station].Platform;
            cameraRig.ShowStation(platform.CameraPosition, platform.CameraLook);
            ui.ShowHud();
        }

        /// <summary>One passenger at a time, front of the line first. Keeps running behind the market for late arrivals.</summary>
        private void BoardPassengers(float dt)
        {
            _boardTimer -= dt;
            if (_boardTimer > 0f) return;

            if (BoardNext())
            {
                _boardTimer = boardInterval;
                if (!_boarding) ui.ShowReport(_report);
            }
            else if (_boarding && !stations[Session.DockedStation].Platform.IsBoarding) OpenMarket();
        }

        private bool BoardNext()
        {
            int station = Session.DockedStation;
            if (!Session.TryBoardNext(out var passenger)) return false;

            _report.Boarded++;
            float door = track.Delta(stations[station].TrackDistance, train.BoardingDistance);
            stations[station].Platform.Board(passenger, door);
            SyncPlatform(station); // everyone behind steps forward
            return true;
        }

        private void SkipBoarding()
        {
            while (BoardNext()) { }
            OpenMarket();
        }

        private void OpenMarket()
        {
            _boarding = false;
            _boardTimer = boardInterval;
            ui.ShowMarket(_report);
        }

        private void EndRun()
        {
            _state = State.GameOver;
            _boarding = false;
            Time.timeScale = 1f;
            locomotive.InputEnabled = false;
            locomotive.Stop();
            compass.AllowRewind = false;
            if (Session.IsDocked) Session.Undock();
            if (bandits != null) bandits.Flee();
            cameraRig.SetMode(ChaseCamera.Mode.Orbit);

            int rank = ScoreStore.Submit(System.DateTime.Now.ToString("dd MMM, HH:mm"), Session.Gold);
            ui.ShowGameOver(Session, rank);
        }

        // ---- Events ---------------------------------------------------------------------------
        private void OnTelegraph(string message) => telegraph.Post(message);

        private void OnWorldEvent(WorldEventKind kind)
        {
            switch (kind)
            {
                case WorldEventKind.BanditWarning:
                    ui.Alarm();
                    if (bandits != null && !Session.IsDocked && !train.HasLostWagons) bandits.Attack();
                    break;
                case WorldEventKind.BanditWave:
                    if (!Session.IsDocked) RaidTrain();
                    break;
                case WorldEventKind.MarketBoom: ui.Flash(new Color(1f, 0.3f, 0.85f, 0.18f)); break;
                case WorldEventKind.SaltStorm:
                    ui.Flash(new Color(0.9f, 0.75f, 0.5f, 0.3f));
                    UpdateStorm();
                    break;
            }
        }

        // ---- Raids ----------------------------------------------------------------------------
        /// <summary>The riders reach the train: they cut the weak coupling, unless armored wagons guard them all.</summary>
        public void RaidTrain()
        {
            if (Session == null || Session.IsDocked) return;
            if (!train.Cut(out float capacity))
            {
                if (!train.HasLostWagons) telegraph.Post("The armored couplings held! The bandits rode off.");
                if (bandits != null && !bandits.IsLooting) bandits.Flee();
                return;
            }

            Session.CutWagons(capacity);
            _wagonMass = train.WagonMass();
            if (bandits != null) bandits.Loot();
            cameraRig.Shake(0.6f);
            ui.Flash(new Color(0.8f, 0.1f, 0.05f, 0.45f));
            ui.Clank();
        }

        private void UpdateLostWagons()
        {
            if (bandits != null && bandits.IsLooting && Session.LootTimeLeft <= 0f) bandits.Flee();
            if (!train.HasLostWagons) return;
            var contact = train.TickLost(Time.deltaTime);
            if (contact == TrainFollowView.Contact.None) return;
            if (contact == TrainFollowView.Contact.FromBehind) telegraph.Post("A yard crew moved the lost wagons to the back of the train.");
            RecoupleWagons();
        }

        private void OnWagonsRestored() => RecoupleWagons();

        private void RecoupleWagons()
        {
            if (!train.HasLostWagons) return;
            train.Recouple();
            Session.RecoupleWagons();
            _wagonMass = train.WagonMass();
            if (bandits != null) bandits.Flee();
            ui.Clank();
        }

        // ---- Track and switches ---------------------------------------------------------------
        /// <summary>A = straight on, D = side line. The switch moves as soon as no wagon stands on it.</summary>
        public void SetSwitch(int branch, bool on)
        {
            if (on && !_branchOpen[branch])
            {
                telegraph.Post("The " + track.BranchName(branch) + " is not built yet. Lay its track at a station.");
                return;
            }
            if (_wantBranch[branch] != on) ui.Click();
            _wantBranch[branch] = on;
        }

        /// <summary>Picks a destination on the map: plans the fastest route and sets the switches for it.</summary>
        public void SetTarget(int station)
        {
            Target = station;
            if (!PlanRoute()) { ClearTarget(); return; }
            for (int b = 0; b < _wantBranch.Length; b++) _wantBranch[b] = Map.RouteTakesBranch(b);
        }

        public void ClearTarget()
        {
            Target = -1;
            Map.ClearRoute();
        }

        /// <summary>The canyon puzzle is solved: its line joins the network.</summary>
        public void OpenCanyon()
        {
            if (CanyonOpen) return;
            OpenBranch(CanyonBranch, true);
            telegraph.Post("The " + track.BranchName(CanyonBranch) + " is open! Pick a town on the map [M] to use it.");
            ui.Clank();
            if (Target >= 0) SetTarget(Target);
        }

        public void UiClick() => ui.Click();

        private bool PlanRoute() => Map.Plan(locomotive.Distance, DockedStation, Target);

        private void OpenBranch(int branch, bool open)
        {
            _branchOpen[branch] = open;
            Map.Network.SetClosed(Map.MainLines + branch, !open);
            track.ShowBranch(branch, open);
        }

        private void ResetSwitches()
        {
            for (int b = 0; b < track.BranchCount; b++)
            {
                _wantBranch[b] = false;
                track.SetBranch(b, false);
                OpenBranch(b, b != CanyonBranch);
            }
            _stormLine = -1;
            Map.Network.StormLine = -1;
            ClearTarget();
            PlaceStations();
        }

        private void PlaceStations()
        {
            for (int i = 0; i < stations.Length; i++)
            {
                stations[i].Reachable = track.FromMain(stations[i].MainDistance, out float distance);
                if (stations[i].Reachable) stations[i].TrackDistance = distance;
            }
        }

        private void UpdateTrack()
        {
            for (int b = 0; b < _wantBranch.Length; b++)
            {
                if (_wantBranch[b] == track.IsOn(b) || compass.IsRewinding || !train.TrySwitch(b, _wantBranch[b])) continue;
                compass.ClearHistory(); // recorded distances belong to the old route
                PlaceStations();
                ui.Clank();
            }

            CurrentLine = Map.LineAt(locomotive.Distance);
            float main = track.ToMain(locomotive.Distance, out int onBranch), best = float.MaxValue;
            NextSwitch = -1;
            for (int b = 0; b < _wantBranch.Length; b++)
            {
                if (b == onBranch) continue;
                float ahead = Mathf.Repeat(track.BranchStart(b) - main, track.MainLength);
                if (ahead < best) { best = ahead; NextSwitch = b; }
            }
            UpdateStorm();
        }

        /// <summary>Tells the network where the storm is; a planned route is searched again when that changes.</summary>
        private void UpdateStorm()
        {
            int line = Session.StormTimeLeft > 0f ? Session.StormLine : -1;
            if (line == _stormLine) return;
            _stormLine = line;
            Map.Network.StormLine = line;
            if (Target >= 0) SetTarget(Target);
        }

        // ---- Helpers --------------------------------------------------------------------------
        private SessionConfig BuildConfig()
        {
            var types = new CargoType[cargo.Length];
            for (int i = 0; i < cargo.Length; i++)
                types[i] = new CargoType { Name = cargo[i].DisplayName, BasePrice = cargo[i].BasePrice, Weight = cargo[i].Weight, Rarity = cargo[i].Rarity };

            var stationConfigs = new StationConfig[stations.Length];
            for (int i = 0; i < stations.Length; i++)
                stationConfigs[i] = new StationConfig
                {
                    Name = stations[i].DisplayName,
                    Produces = Indices(stations[i].Produces),
                    Demands = Indices(stations[i].Demands),
                    PlatformCapacity = stations[i].PlatformCapacity,
                };

            _wagonMass = train.WagonMass();

            return new SessionConfig
            {
                Cargo = types,
                Stations = stationConfigs,
                DayLength = settings != null ? settings.DayLength : dayLength,
                StartGold = settings != null ? settings.StartGold : startGold,
                GoalGold = GoalGold,
                Seats = settings != null ? settings.Seats : seats,
                Timings = settings != null ? settings.Timings() : new EventTimings(),
                CargoCapacity = train.CargoCapacity(),
                StormLines = Map.MainLineNames(),
                Seed = System.Environment.TickCount,
            };
        }

        private int[] Indices(CargoDefinition[] defs)
        {
            if (defs == null) return System.Array.Empty<int>();
            var result = new int[defs.Length];
            int count = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                int index = System.Array.IndexOf(cargo, defs[i]);
                if (index >= 0) result[count++] = index;
            }
            if (count < result.Length) System.Array.Resize(ref result, count);
            return result;
        }

        private void RefreshStationVisuals()
        {
            for (int i = 0; i < stations.Length; i++)
            {
                var s = stations[i];
                SyncPlatform(i);
                int lamp = Session != null && Session.BoostStation == i ? 2 : (_state == State.Playing && NextStation == i ? 1 : 0);
                s.SetLamp(lamp);
            }
        }

        private void SyncPlatform(int station)
        {
            var platform = stations[station].Platform;
            if (Session == null) platform.Sync(_menuCrowd, 2 + station % 3, true);
            else platform.Sync(_line, Session.CopyWaiting(station, _line), false);
        }

        private void ClearPlatforms()
        {
            for (int i = 0; i < stations.Length; i++) stations[i].Platform.Clear();
        }

        private void ApplyWeather(float storm)
        {
            RenderSettings.fogColor = Color.Lerp(clearFog, stormFog, storm);
            RenderSettings.fogDensity = Mathf.Lerp(clearFogDensity, stormFogDensity, storm);
            if (sun != null) sun.intensity = Mathf.Lerp(_sunIntensity, _sunIntensity * 0.45f, storm);
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = RenderSettings.fogColor;
        }
    }
}
