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
        public enum State { Menu, Playing, Docked, Paused, GameOver }

        [Header("Scene")]
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private LocomotiveFx locomotiveFx;
        [SerializeField] private TrainFollowView train;
        [SerializeField] private TrackPath track;
        [SerializeField] private TimeCompassRecorder compass;
        [SerializeField] private TelegraphFeed telegraph;
        [SerializeField] private ChaseCamera cameraRig;
        [SerializeField] private GameUI ui;
        [SerializeField] private StationMarker[] stations;
        [SerializeField] private CargoDefinition[] cargo;

        [Header("Run")]
        [SerializeField, Min(30f)] private float dayLength = 300f;
        [SerializeField, Min(0)] private int startGold = 300;
        [SerializeField, Min(1)] private int goalGold = 3000;
        [SerializeField, Min(1)] private int seats = 12;
        [SerializeField, Min(1f)] private float dockRange = 7f;
        [SerializeField, Min(0.1f)] private float dockSpeed = 1.2f;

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

        public CaravanSession Session { get; private set; }
        public State Current => _state;
        public int DockedStation => Session != null ? Session.DockedStation : -1;
        public int NextStation { get; private set; } = -1;
        public float NextStationDistance { get; private set; }
        public bool TooFastToDock { get; private set; }
        public float SpeedKmh => locomotive != null ? Mathf.Abs(locomotive.Speed) * 3.6f * 2.5f : 0f; // toy scale
        public float Throttle => locomotive != null ? locomotive.Throttle : 0f;
        public float CompassCharge => compass != null ? compass.Charge : 0f;
        public bool IsRewinding => compass != null && compass.IsRewinding;
        public TelegraphFeed Telegraph => telegraph;
        public TrainFollowView Train => train;
        public int StationCount => stations.Length;
        public StationMarker Station(int index) => stations[index];
        public CargoDefinition CargoDef(int index) => cargo[index];
        public int CargoCount => cargo != null ? cargo.Length : 0;

        private void Awake()
        {
            Application.targetFrameRate = 120;
            if (track != null) track.Rebuild();
            for (int i = 0; i < stations.Length; i++)
                stations[i].TrackDistance = track != null ? track.ClosestDistance(stations[i].transform.position) : 0f;
            if (sun != null) _sunIntensity = sun.intensity;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            ApplyWeather(0f);
        }

        private void Start() => EnterMenu();

        // ---- Flow -----------------------------------------------------------------------------
        public void EnterMenu()
        {
            Time.timeScale = 1f;
            Session = null;
            _state = State.Menu;
            locomotive.InputEnabled = false;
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
            train.ResetToStart();
            locomotive.ResetTo(stations[0].TrackDistance);
            train.SnapToLocomotive();
            compass.ResetCompass();

            Session = new CaravanSession(BuildConfig());
            Session.Telegraph += OnTelegraph;
            Session.EventFired += OnWorldEvent;
            _storm01 = 0f;

            cameraRig.SetMode(ChaseCamera.Mode.Chase, true);
            telegraph.Post("Contract: earn $" + goalGold.ToString("N0") + " before sundown. Good luck, conductor.");
            Dock(0, silent: true);
        }

        public void Depart()
        {
            if (_state != State.Docked) return;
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

        public void Resume()
        {
            if (_state != State.Paused) return;
            Time.timeScale = 1f;
            _state = _resumeState;
            if (_state == State.Docked) ui.ShowMarket(default, false);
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
            _wagonMass += next.Mass;
            telegraph.Post("New " + next.DisplayName + " coupled: +" + next.Capacity + " t of cargo space.");
            return true;
        }

        public bool BuyArmor()
        {
            if (_state != State.Docked || !Session.BuyArmor()) return false;
            telegraph.Post("Armor plating fitted. Raids now take less.");
            return true;
        }

        // ---- Frame ----------------------------------------------------------------------------
        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) OnEscape();
                if (keyboard.cKey.wasPressedThisFrame && (_state == State.Playing || _state == State.Docked)) cameraRig.ToggleOverview();
                if (_state == State.Docked && (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
                    Depart();
            }

            if (_state == State.Playing || _state == State.Docked)
            {
                Session.Tick(Time.deltaTime);
                float targetStorm = Session.StormTimeLeft > 0f ? 1f : 0f;
                _storm01 = Mathf.MoveTowards(_storm01, targetStorm, Time.deltaTime * 0.4f);
                ApplyWeather(_storm01);
                locomotive.SpeedFactor = Session.SpeedFactor;
                locomotive.MassFactor = 1.25f / (1f + (Session.CargoWeight + _wagonMass * 0.5f) / 220f);

                if (_state == State.Playing)
                {
                    TrackStations();
                    if (_state == State.Playing && Session.IsOver) EndRun();
                }
                else if (Session.IsOver) EndRun();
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
                case State.Docked:
                case State.Paused: TogglePause(); break;
            }
        }

        private void TrackStations()
        {
            float here = locomotive.Distance;
            int inZone = -1, next = -1;
            float bestAhead = float.MaxValue;

            for (int i = 0; i < stations.Length; i++)
            {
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
            var report = Session.Dock(station);
            _state = State.Docked;
            TooFastToDock = false;
            locomotive.Stop();
            locomotive.InputEnabled = false;
            compass.AllowRewind = false;
            ui.ShowMarket(report, !silent);
        }

        private void EndRun()
        {
            _state = State.GameOver;
            Time.timeScale = 1f;
            locomotive.InputEnabled = false;
            locomotive.Stop();
            compass.AllowRewind = false;
            if (Session.IsDocked) Session.Undock();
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
                case WorldEventKind.BanditWarning: ui.Alarm(); break;
                case WorldEventKind.BanditWave:
                    if (!Session.IsDocked)
                    {
                        cameraRig.Shake(0.6f);
                        ui.Flash(new Color(0.8f, 0.1f, 0.05f, 0.45f));
                    }
                    break;
                case WorldEventKind.MarketBoom: ui.Flash(new Color(1f, 0.3f, 0.85f, 0.18f)); break;
                case WorldEventKind.SaltStorm: ui.Flash(new Color(0.9f, 0.75f, 0.5f, 0.3f)); break;
            }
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
                };

            _wagonMass = 0f;
            for (var n = train.Chain.Locomotive?.Next; n != null; n = n.Next) _wagonMass += n.Value.Mass;

            return new SessionConfig
            {
                Cargo = types,
                Stations = stationConfigs,
                DayLength = dayLength,
                StartGold = startGold,
                GoalGold = goalGold,
                Seats = seats,
                CargoCapacity = train.CargoCapacity(),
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
                s.ShowWaiting(Session != null ? Session.WaitingAt(i) : 2 + i % 3);
                int lamp = Session != null && Session.BoostStation == i ? 2 : (_state == State.Playing && NextStation == i ? 1 : 0);
                s.SetLamp(lamp);
            }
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
