using IronCaravan.Runtime.UI;
using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Every screen of the game, built in code at Awake: main menu, how-to, leaderboard, HUD, market,
    /// pause and sundown. Modal screens go through the UIScreenStack; the HUD is a separate layer.
    /// Text only changes when the value behind it changes, so the HUD costs ~nothing per frame.
    /// </summary>
    public sealed class GameUI : MonoBehaviour
    {
        [SerializeField] private GameManager game;

        private UIScreenStack _stack;
        private AudioSource _audio;
        private RectTransform _root;
        private MapPanel _map;
        private YardPanel _yard;
        private CanyonPanel _canyon;
        private Button _canyonButton;
        private Text _switchText;
        private int _shownSwitch = -99;
        private GameObject _menu, _howTo, _board, _gameRoot, _market, _pause, _over, _hud;
        private Image _flash;
        private float _flashAlpha;

        // HUD
        private Text _gold, _goal, _clock, _nextName, _nextDistance, _passengers, _cargo, _speed, _alert, _compassLabel;
        private Bar _goalBar, _dayBar, _cargoBar, _throttleBar, _compassBar;
        private readonly Text[] _ticker = new Text[3];
        private readonly string[] _tickerLines = new string[3];
        private readonly float[] _tickerAge = new float[3];
        // Every text that changes while driving, made once: the HUD only picks one, it never builds a string.
        private readonly string[] _speedTexts = new string[161];
        private readonly string[] _meterTexts = new string[501];
        private readonly string[] _clockTexts = new string[3601];
        private bool _shownDocked;
        private RectTransform _needle;
        private Text _guide, _guideTitle;
        private Advice _advice;
        private bool _adviceTurkish;
        private float _adviceTimer;
        private Transform _hinted;
        private Button _autoLoadButton, _sellAllButton, _departButton;
        private BriefingPanel _briefing;
        private int _shownGold = -1, _shownSeconds = -1, _shownNext = -2, _shownMeters = -1, _shownOnboard = -1, _shownForNext = -1, _shownCargo = -1, _shownSpeed = -1;
        private string _shownAlert;

        // Market
        private Text _marketTitle, _marketReport, _marketTags, _marketGold, _marketHold, _marketSeats;
        private Button _wagonButton, _armorButton;
        private MarketRow[] _rows;
        private Text[] _headers;
        private readonly MarketBoard _sortBoard = new MarketBoard(16);
        private MarketColumn _sortColumn = MarketColumn.Name;
        private bool _sortDescending;
        private float _marketRefresh;

        // Leaderboard and game over
        private Text _boardList, _overTitle, _overVerdict, _overStats, _overRank;

        /// <summary>True while the map covers the screen.</summary>
        public bool MapOpen => _map != null && _map.Root.activeSelf;
        /// <summary>True while the shunting yard or the track editor is open on top of the market.</summary>
        public bool StationPanelOpen => _yard != null && (_yard.Root.activeSelf || _canyon.Root.activeSelf);

        private void Awake()
        {
            BuildTexts();
            EnsureEventSystem();
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.ignoreListenerPause = true;

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;

            _stack = gameObject.AddComponent<UIScreenStack>();
            _stack.HandleEscape = false; // the game manager decides what Escape means

            BuildHud();
            _gameRoot = UIKit.Rect("GameRoot", _root).Fill().gameObject;
            BuildMenu();
            BuildHowTo();
            BuildLeaderboard();
            BuildMarket();
            BuildPause();
            BuildGameOver();

            _flash = UIKit.Image("Flash", _root, new Color(1f, 1f, 1f, 0f));
            _flash.rectTransform.Fill();

            foreach (var screen in new[] { _menu, _howTo, _board, _gameRoot, _market, _pause, _over }) screen.SetActive(false);
            BuildPanels();
            _hud.SetActive(false);
        }

        private void BuildTexts()
        {
            for (int i = 0; i < _speedTexts.Length; i++) _speedTexts[i] = i + "<size=20> km/h</size>";
            for (int i = 0; i < _meterTexts.Length; i++) _meterTexts[i] = i + " m";
            for (int i = 0; i < _clockTexts.Length; i++) _clockTexts[i] = "SUNDOWN IN  " + i / 60 + ":" + (i % 60).ToString("00");
        }

        private static string Pick(string[] texts, int index) => texts[Mathf.Clamp(index, 0, texts.Length - 1)];

        private void OnEnable()
        {
            if (game != null && game.Telegraph != null) game.Telegraph.MessageArrived += OnTelegraph;
        }

        private void OnDisable()
        {
            if (game != null && game.Telegraph != null) game.Telegraph.MessageArrived -= OnTelegraph;
        }

        // ---- Screens (called by the game manager) ---------------------------------------------
        public void ShowMenu()
        {
            _hud.SetActive(false);
            ClearTicker();
            _stack.ResetTo(_menu);
        }

        public void ShowHud()
        {
            _hud.SetActive(true);
            _stack.ResetTo(_gameRoot);
        }

        /// <summary>Opens the market after docking, with the arrival report.</summary>
        public void ShowMarket(DockReport report)
        {
            ShowReport(report);
            if (report.Fares > 0) Play(SoundKit.Coin, 0.8f);
            ReopenMarket();
        }

        /// <summary>Shows the market again (after a pause) with the report it already had.</summary>
        public void ReopenMarket()
        {
            _hud.SetActive(true);
            _stack.ResetTo(_gameRoot);
            _stack.Push(_market);

            int station = game.Session.DockedStation;
            _marketTitle.text = game.Session.StationName(station).ToUpperInvariant();
            _marketTags.text = TradeTags(station);
            RefreshMarket();
        }

        public void ShowReport(DockReport report)
        {
            var session = game.Session;
            string text = report.Delivered > 0
                ? "Delivered " + report.Delivered + (report.Delivered == 1 ? " passenger" : " passengers") + "  <color=#" + UIKit.Hex(UIKit.Good) + ">+$" + report.Fares + "</color>"
                : "No passengers for this stop";
            _marketReport.text = text + "    ·    " + report.Boarded + " boarded    ·    " + session.WaitingAt(session.DockedStation) + " still waiting";
        }

        public void ShowPause()
        {
            _stack.Push(_pause);
            Play(SoundKit.Click, 0.6f);
        }

        public void HidePause() => _stack.Back();

        public void ShowMap()
        {
            _map.Refresh();
            _stack.ResetTo(_gameRoot);
            _stack.Push(_map.Root);
            Click();
        }

        private void OpenYard()
        {
            _yard.Refresh();
            _stack.Push(_yard.Root);
        }

        private void OpenCanyon()
        {
            _canyon.Refresh();
            _stack.Push(_canyon.Root);
        }

        public void ShowGameOver(CaravanSession session, int rank)
        {
            _hud.SetActive(false);
            _stack.ResetTo(_over);

            int gold = session.Gold, goal = session.GoalGold;
            string verdict = gold >= goal * 1.5f ? "RAIL BARON" : gold >= goal ? "CONTRACT FULFILLED" : gold >= goal * 0.5f ? "HONEST MERCHANT" : "BACK TO THE MINES";
            _overTitle.text = "SUNDOWN";
            _overVerdict.text = verdict;
            _overVerdict.color = gold >= goal ? UIKit.Brass : UIKit.Muted;
            _overStats.text =
                "Final purse            <color=#F2CE86>$" + gold.ToString("N0") + "</color>   (contract $" + goal.ToString("N0") + ")\n" +
                "Trade profit           $" + session.TradeProfit.ToString("N0") + "\n" +
                "Passenger fares        $" + session.FaresEarned.ToString("N0") + "   (" + session.PassengersDelivered + " delivered)\n" +
                "Crates lost to raids   " + session.CratesLost + "\n" +
                "Wagons bought          " + session.WagonsBought + "      Armored wagons  " + session.ArmoredWagons;
            _overRank.text = rank > 0 ? "New leaderboard entry: #" + rank : "Not on the leaderboard this time.";
            Play(gold >= goal ? SoundKit.Coin : SoundKit.Click, 1f);
        }

        public void Back()
        {
            if (!_stack.Back()) return;
            Click();
            if (_market.activeSelf) RefreshMarket();
        }

        public void Flash(Color color)
        {
            _flash.color = color;
            _flashAlpha = color.a;
        }

        public void Click() => Play(SoundKit.Click, 0.5f);
        public void Clank() => Play(SoundKit.Clank, 0.8f);
        public void Alarm() => Play(SoundKit.Alarm, 0.7f);

        // ---- Frame ----------------------------------------------------------------------------
        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_flashAlpha > 0f)
            {
                _flashAlpha = Mathf.MoveTowards(_flashAlpha, 0f, dt * 0.6f);
                var c = _flash.color; c.a = _flashAlpha; _flash.color = c;
            }

            for (int i = 0; i < _ticker.Length; i++)
            {
                if (_tickerLines[i] == null) continue;
                _tickerAge[i] += dt;
                var c = _ticker[i].color;
                c.a = Mathf.Clamp(1.4f - _tickerAge[i] / 10f, 0.4f, 1f); // old news stays readable
                _ticker[i].color = c;
            }

            var session = game != null ? game.Session : null;
            if (session == null || !_hud.activeSelf) return;
            UpdateHud(session);

            if (_canyon.Root.activeSelf) _canyon.Tick();
            if (_market.activeSelf)
            {
                _marketRefresh -= dt;
                if (_marketRefresh <= 0f) RefreshMarket();
            }
        }

        private void UpdateHud(CaravanSession s)
        {
            if (s.Gold != _shownGold)
            {
                _gold.text = "$" + s.Gold.ToString("N0");
                _goalBar.Value = s.Gold / (float)s.GoalGold;
                _goalBar.Color = s.Gold >= s.GoalGold ? UIKit.Good : UIKit.Brass;
                _goal.text = s.GoalReached ? "Contract met! Keep earning." : "Contract  $" + s.GoalGold.ToString("N0");
                _shownGold = s.Gold;
            }

            int seconds = Mathf.CeilToInt(s.TimeLeft);
            if (seconds != _shownSeconds)
            {
                _clock.text = Pick(_clockTexts, seconds);
                _clock.color = seconds <= 30 ? UIKit.Bad : UIKit.Paper;
                _dayBar.Value = s.TimeLeft / s.DayLength;
                _shownSeconds = seconds;
            }

            int next = s.IsDocked ? s.DockedStation : game.NextStation;
            int meters = s.IsDocked ? (game.IsBoarding ? -2 : 0) : Mathf.RoundToInt(game.NextStationDistance);
            if (next != _shownNext || meters != _shownMeters)
            {
                if (next != _shownNext || s.IsDocked != _shownDocked) _nextName.text = next < 0 ? "-" : (s.IsDocked ? "Docked at " : "Next stop  ") + s.StationName(next);
                _nextDistance.text = game.IsBoarding ? "Passengers boarding" : s.IsDocked ? "Press W to depart" : Pick(_meterTexts, meters);
                _shownNext = next;
                _shownDocked = s.IsDocked;
                _shownMeters = meters;
            }

            int forNext = next >= 0 ? s.PassengersFor(next) : 0;
            if (s.Onboard != _shownOnboard || forNext != _shownForNext)
            {
                _passengers.text = "Passengers  " + s.Onboard + " / " + s.Seats + (forNext > 0 && !s.IsDocked ? "   (" + forNext + " get off next)" : "");
                _shownOnboard = s.Onboard;
                _shownForNext = forNext;
            }

            int cargo = Mathf.RoundToInt(s.CargoWeight * 10f) + Mathf.RoundToInt(s.CargoCapacity) * 100000;
            if (cargo != _shownCargo)
            {
                _cargo.text = "Cargo  " + s.CargoWeight.ToString("0") + " / " + s.CargoCapacity.ToString("0") + " t";
                _cargoBar.Value = s.CargoWeight / Mathf.Max(1f, s.CargoCapacity);
                _shownCargo = cargo;
            }

            int speed = Mathf.RoundToInt(game.SpeedKmh);
            if (speed != _shownSpeed)
            {
                _speed.text = Pick(_speedTexts, speed);
                _shownSpeed = speed;
            }
            _needle.localRotation = Quaternion.Euler(0f, 0f, 120f - 240f * Mathf.Clamp01(game.SpeedKmh / 110f));
            _throttleBar.Value = game.SpeedKmh / 110f;
            _throttleBar.Color = game.Throttle > 0f ? UIKit.Brass : game.Throttle < 0f ? UIKit.Bad : UIKit.Muted;
            _compassBar.Value = game.CompassCharge;
            _compassBar.Color = game.IsRewinding ? UIKit.Boom : new Color(0.45f, 0.75f, 1f);

            int nextSwitch = game.NextSwitch;
            int switchKey = nextSwitch < 0 ? -1 : nextSwitch * 4 + (game.IsBranchOpen(nextSwitch) ? 2 : 0) + (game.SwitchSetToBranch(nextSwitch) ? 1 : 0) + (game.Target + 1) * 100;
            if (switchKey != _shownSwitch)
            {
                _shownSwitch = switchKey;
                _switchText.text = SwitchText(s, nextSwitch);
            }

            UpdateGuide(s);

            string alert = AlertFor(s);
            if (!ReferenceEquals(alert, _shownAlert) && alert != _shownAlert)
            {
                _alert.text = alert ?? string.Empty;
                _alert.transform.parent.gameObject.SetActive(alert != null);
                _shownAlert = alert;
            }
        }

        /// <summary>Looks at the situation four times a second and tells the player the next step; its button pulses.</summary>
        private void UpdateGuide(CaravanSession s)
        {
            _adviceTimer -= Time.unscaledDeltaTime;
            if (_adviceTimer <= 0f)
            {
                _adviceTimer = 0.25f;
                var advice = s.IsDocked
                    ? Advisor.AtStation(s, game.IsBoarding, game.Train.CanAddWagon)
                    : Advisor.OnTheLine(s, game.Speed, game.NextStation, game.NextStationDistance);
                if (!advice.Equals(_advice) || _adviceTurkish != HelpText.Turkish)
                {
                    _advice = advice;
                    _adviceTurkish = HelpText.Turkish;
                    _guideTitle.text = HelpText.GuideTitle;
                    _guide.text = HelpText.For(advice, s);
                    Hint(ButtonFor(advice));
                }
            }
            if (_hinted != null) _hinted.localScale = Vector3.one * (1.04f + 0.04f * Mathf.Sin(Time.unscaledTime * 6f));
        }

        private Button ButtonFor(in Advice advice)
        {
            switch (advice.Kind)
            {
                case AdviceKind.Sell: return advice.Cargo < _rows.Length ? _rows[advice.Cargo].SellAll : null;
                case AdviceKind.SellEverything: return _sellAllButton;
                case AdviceKind.BuyWagon: return _wagonButton;
                case AdviceKind.Buy: return _autoLoadButton;
                case AdviceKind.DepartWithCargo:
                case AdviceKind.DepartEmpty: return _departButton;
                default: return null;
            }
        }

        private void Hint(Button button)
        {
            if (_hinted != null) _hinted.localScale = Vector3.one;
            _hinted = button != null ? button.transform : null;
        }

        private string SwitchText(CaravanSession s, int branch)
        {
            string target = game.Target >= 0 ? "Heading for <color=#" + UIKit.Hex(UIKit.Brass) + ">" + s.StationName(game.Target) + "</color>\n" : "[M] map\n";
            if (branch < 0) return target;
            if (!game.IsBranchOpen(branch)) return target + "Next switch: straight on (" + game.Track.BranchName(branch) + " not built)";
            return target + "Next switch: " + (game.SwitchSetToBranch(branch) ? "<color=#" + UIKit.Hex(UIKit.Good) + ">" + game.Track.BranchName(branch) + "</color>  [A] straight" : "straight on  [D] " + game.Track.BranchName(branch));
        }

        private string _alertCache;
        private int _alertKey = int.MinValue;

        /// <summary>Highest-priority warning; cached so the string is rebuilt only when its numbers change.</summary>
        private string AlertFor(CaravanSession s)
        {
            int key; string text;
            if (game.IsBoarding)
            {
                key = 500 + s.Onboard;
                if (key == _alertKey) return _alertCache;
                text = "Boarding  " + s.Onboard + " / " + s.Seats + "   -   [E] skip to market";
            }
            else if (s.BanditsIncoming && !s.IsDocked)
            {
                key = 1000 + Mathf.CeilToInt(s.BanditEta);
                if (key == _alertKey) return _alertCache;
                text = "<color=#" + UIKit.Hex(UIKit.Bad) + ">BANDITS IN " + Mathf.CeilToInt(s.BanditEta) + " s</color>  -  reach a station!";
            }
            else if (s.HasCutWagons && s.LootTimeLeft > 0f)
            {
                key = 5000 + Mathf.CeilToInt(s.LootTimeLeft);
                if (key == _alertKey) return _alertCache;
                text = "<color=#" + UIKit.Hex(UIKit.Bad) + ">WAGONS CUT OFF</color>  -  back up  [S]  or rewind  [R]   (" + Mathf.CeilToInt(s.LootTimeLeft) + " s)";
            }
            else if (game.TooFastToDock)
            {
                key = 2000;
                if (key == _alertKey) return _alertCache;
                text = "Too fast to dock  -  ease off  [S]  or brake  [Space]";
            }
            else if (s.StormOn(game.CurrentLine))
            {
                key = 3000 + Mathf.CeilToInt(s.StormTimeLeft);
                if (key == _alertKey) return _alertCache;
                text = "SALT STORM on this line  -  top speed cut  (" + Mathf.CeilToInt(s.StormTimeLeft) + " s)";
            }
            else if (s.BoostStation >= 0)
            {
                key = 4000 + s.BoostStation * 100 + s.BoostCargo;
                if (key == _alertKey) return _alertCache;
                text = "<color=#" + UIKit.Hex(UIKit.Boom) + ">BOOM</color>  " + s.StationName(s.BoostStation) + " pays double for " + s.Cargo(s.BoostCargo).Name;
            }
            else
            {
                _alertKey = 0;
                _alertCache = null;
                return null;
            }

            _alertKey = key;
            _alertCache = text;
            return text;
        }

        // ---- Market ---------------------------------------------------------------------------
        private void RefreshMarket()
        {
            _marketRefresh = 1f;
            var s = game.Session;
            if (s == null || !s.IsDocked) return;
            int here = s.DockedStation;

            for (int c = 0; c < _rows.Length && c < s.CargoTypeCount; c++)
            {
                var row = _rows[c];
                int buy = s.BuyPrice(here, c), sell = s.SellPrice(here, c);
                int best = -1, bestPrice = 0;
                for (int st = 0; st < s.StationCount; st++)
                {
                    if (st == here) continue;
                    int p = s.SellPrice(st, c);
                    if (p > bestPrice) { bestPrice = p; best = st; }
                }

                string tag = s.Produces(here, c) ? "  <color=#" + UIKit.Hex(UIKit.Good) + "><size=16>CHEAP</size></color>"
                    : s.Demands(here, c) ? "  <color=#" + UIKit.Hex(UIKit.Brass) + "><size=16>WANTED</size></color>" : "";
                if (s.BoostStation == here && s.BoostCargo == c) tag = "  <color=#" + UIKit.Hex(UIKit.Boom) + "><size=16>BOOM x2</size></color>";

                row.Name.text = s.Cargo(c).Name + tag;
                row.Buy.text = "$" + buy;
                row.Sell.text = "$" + sell;
                int margin = bestPrice - buy;
                row.Best.text = best < 0 ? "-" : "$" + bestPrice + " <size=16>" + s.StationName(best) + "</size>  <color=#" +
                    UIKit.Hex(margin > 0 ? UIKit.Good : UIKit.Bad) + "><size=16>" + (margin > 0 ? "+" : "") + margin + "</size></color>";
                row.Held.text = s.Held(c).ToString();
                row.BuyOne.interactable = s.Gold >= buy && s.CargoSpace >= s.Cargo(c).Weight;
                row.BuyFive.interactable = row.BuyOne.interactable;
                row.SellOne.interactable = s.Held(c) > 0;
                row.SellAll.interactable = s.Held(c) > 0;
            }

            ApplySort(s, here);

            _marketGold.text = "$" + s.Gold.ToString("N0");
            _marketHold.text = s.CargoWeight.ToString("0") + " / " + s.CargoCapacity.ToString("0") + " t";
            _marketSeats.text = s.Onboard + " / " + s.Seats;

            _canyonButton.interactable = game.HasCanyon;
            _canyonButton.SetLabel(game.CanyonOpen ? "Canyon Line  (open)" : "Lay Canyon Track");
            bool canWagon = game.Train.CanAddWagon;
            _wagonButton.SetLabel(canWagon ? "Buy Wagon  $" + s.WagonCost : "Train is full");
            _wagonButton.interactable = canWagon && s.Gold >= s.WagonCost;
            bool canArmor = game.Train.HasRoom && game.Train.ArmoredWagon != null;
            _armorButton.SetLabel(canArmor ? "Armor Wagon $" + s.ArmorCost : "No room");
            _armorButton.interactable = canArmor && s.Gold >= s.ArmorCost;
        }

        private void ApplySort(CaravanSession s, int station)
        {
            s.FillMarket(station, _sortBoard);
            _sortBoard.SortBy(_sortColumn, _sortDescending);
            for (int i = 0; i < _sortBoard.Count; i++) { int id = _sortBoard[i].CargoId; if (id < _rows.Length) _rows[id].Root.SetSiblingIndex(i); }
        }

        private void SortBy(MarketColumn column, int headerIndex)
        {
            _sortDescending = _sortColumn == column && !_sortDescending;
            _sortColumn = column;
            for (int i = 0; i < _headers.Length; i++)
            {
                string t = _headers[i].text.TrimEnd(' ', '^', 'v');
                _headers[i].text = i == headerIndex ? t + (_sortDescending ? "  v" : "  ^") : t;
            }
            Play(SoundKit.Click, 0.5f);
            RefreshMarket();
        }

        private void Trade(int cargo, int amount)
        {
            var s = game.Session;
            if (s == null) return;
            int done = amount > 0 ? s.Buy(cargo, amount) : s.Sell(cargo, -amount);
            if (done > 0) Play(amount > 0 ? SoundKit.Click : SoundKit.Coin, 0.7f);
            RefreshMarket();
        }

        private string TradeTags(int station)
        {
            var s = game.Session;
            var cheap = new System.Text.StringBuilder();
            var wanted = new System.Text.StringBuilder();
            for (int c = 0; c < s.CargoTypeCount; c++)
            {
                if (s.Produces(station, c)) cheap.Append(cheap.Length > 0 ? ", " : "").Append(s.Cargo(c).Name);
                if (s.Demands(station, c)) wanted.Append(wanted.Length > 0 ? ", " : "").Append(s.Cargo(c).Name);
            }
            return "Sells cheap: <color=#" + UIKit.Hex(UIKit.Good) + ">" + (cheap.Length > 0 ? cheap.ToString() : "-") +
                   "</color>      Pays well for: <color=#" + UIKit.Hex(UIKit.Brass) + ">" + (wanted.Length > 0 ? wanted.ToString() : "-") + "</color>";
        }

        // ---- Telegraph ------------------------------------------------------------------------
        private void OnTelegraph(string message)
        {
            for (int i = 0; i < _ticker.Length - 1; i++)
            {
                _tickerLines[i] = _tickerLines[i + 1];
                _tickerAge[i] = _tickerAge[i + 1];
                _ticker[i].text = _tickerLines[i] ?? string.Empty;
            }
            int last = _ticker.Length - 1;
            _tickerLines[last] = message;
            _tickerAge[last] = 0f;
            _ticker[last].text = message;
            Play(SoundKit.Click, 0.35f);
        }

        private void ClearTicker()
        {
            for (int i = 0; i < _ticker.Length; i++)
            {
                _tickerLines[i] = null;
                _ticker[i].text = string.Empty;
            }
        }

        // ---- Building -------------------------------------------------------------------------
        private Button Btn(Transform parent, string text, UnityEngine.Events.UnityAction onClick, int size = 24, bool primary = false)
        {
            var button = UIKit.Button(text, parent, text, onClick, size, primary);
            button.onClick.AddListener(() => Play(SoundKit.Click, 0.5f));
            return button;
        }

        private void BuildMenu()
        {
            var screen = UIKit.Rect("MainMenu", _root).Fill();
            _menu = screen.gameObject;

            // Gears turn behind a riveted board; copper pipes carry the buttons.
            UIKit.Gear(screen, false, 300f, new Vector2(0f, 1f), new Vector2(630f, -150f), 10f);
            UIKit.Gear(screen, true, 210f, new Vector2(0f, 1f), new Vector2(660f, -388f), -14f);
            UIKit.Gear(screen, true, 260f, Vector2.zero, new Vector2(630f, 120f), -8f);
            var shade = UIKit.Frame("Board", screen, UIKit.Panel);
            shade.rectTransform.Place(Vector2.zero, new Vector2(0f, 1f), new Vector2(24f, 24f), new Vector2(640f, -24f));

            var title = UIKit.Title("Title", shade.transform, "IRON\nCARAVAN", 88, UIKit.Brass, TextAnchor.UpperLeft);
            title.lineSpacing = 0.9f;
            title.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(70f, -330f), new Vector2(-40f, -70f));
            var tag = UIKit.Label("Tagline", shade.transform, "Run the salt line. Buy low, haul hard, sell high,\nand make your fortune before the sun goes down.", 22, UIKit.Muted, TextAnchor.UpperLeft);
            tag.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(72f, -410f), new Vector2(-40f, -330f));

            UIKit.Pipe(shade.transform, 150f, -450f, -860f);
            UIKit.Pipe(shade.transform, 466f, -450f, -860f);
            var column = UIKit.Rect("Buttons", shade.transform).Place(new Vector2(0f, 1f), Vector2.one, new Vector2(70f, -890f), new Vector2(-70f, -490f));
            UIKit.Column(column, 16f);
            Btn(column, "NEW RUN", () => { _briefing.Refresh(); _stack.Push(_briefing.Root); }, 30, true).Size(height: 72f);
            Btn(column, "How to Play", () => _stack.Push(_howTo), 26).Size(height: 60f);
            Btn(column, "Leaderboard", () => { RefreshBoard(); _stack.Push(_board); }, 26).Size(height: 60f);
            Button language = null;
            language = Btn(column, HelpText.LanguageButton, () => { HelpText.Turkish = !HelpText.Turkish; language.SetLabel(HelpText.LanguageButton); }, 24).Size(height: 60f);
            Btn(column, "Quit", () => game.QuitGame(), 26).Size(height: 60f);

            var credits = UIKit.Label("Credits", shade.transform, "Unity 101 data-structures project  ·  Models: Kenney Train Kit (CC0)\nFonts: Rye, Zilla Slab (OFL)", 16, UIKit.Muted, TextAnchor.LowerLeft);
            credits.rectTransform.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(72f, 44f), new Vector2(-30f, 100f));
        }

        private RectTransform Modal(string name, Vector2 size, string heading, out GameObject screen)
        {
            var rt = UIKit.Rect(name, _root).Fill();
            screen = rt.gameObject;
            UIKit.Image("Dim", rt, new Color(0f, 0f, 0f, 0.55f), true).rectTransform.Fill();
            var panel = UIKit.Frame("Panel", rt, UIKit.Panel).rectTransform.Box(new Vector2(0.5f, 0.5f), size, Vector2.zero);
            // Cream name plate on the top edge, a gear peeking out at each end.
            float plateWidth = Mathf.Min(size.x - 160f, 600f);
            UIKit.Gear(panel, false, 128f, new Vector2(0.5f, 1f), new Vector2(-plateWidth * 0.5f, 0f), 14f);
            UIKit.Gear(panel, true, 128f, new Vector2(0.5f, 1f), new Vector2(plateWidth * 0.5f, 0f), -14f);
            var plate = UIKit.Art("Plate", panel, "plate", UIKit.PanelLight);
            plate.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-plateWidth * 0.5f, -48f), new Vector2(plateWidth * 0.5f, 38f));
            var title = UIKit.Title("Heading", panel, heading, 40, UIKit.Brass, TextAnchor.MiddleCenter);
            title.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -48f), new Vector2(-30f, 38f));
            if (plate.sprite != null) title.OnPaper();
            return panel;
        }

        private void BuildHowTo()
        {
            var panel = Modal("HowTo", new Vector2(1180f, 860f), "HOW TO PLAY", out _howTo);
            var body = UIKit.Label("Body", panel,
                "<color=#F2CE86>Goal</color>   Earn the contract sum before sundown. Your final purse is your score.\n\n" +
                "<color=#F2CE86>Drive</color>   <color=#E8A33D>W / Up</color> throttle   <color=#E8A33D>S / Down</color> brake and reverse   <color=#E8A33D>Space</color> hard brake   <color=#E8A33D>C</color> overview camera\n\n" +
                "<color=#F2CE86>Dock</color>   Roll slowly into a platform to stop there. Passengers for that station get off and pay; new ones walk on one by one, VIPs first. <color=#E8A33D>E</color> skips the boarding.\n\n" +
                "<color=#F2CE86>Trade</color>   Each town sells some cargo cheap and pays well for others. Buy where it is cheap, sell where it is wanted. " +
                "Click a column header to sort the market. <i>Auto Load</i> fills the hold with the best profit per ton.\n\n" +
                "<color=#F2CE86>Upgrade</color>   More wagons carry more cargo but pull slower. An armored wagon goes into the middle of the train and guards the couplings next to it.\n\n" +
                "<color=#F2CE86>Telegraph</color>   Salt storms slow one line, bandits cut wagons off trains caught between stations, and price booms pay double for a while. " +
                "Back up slowly to couple lost wagons again.\n\n" +
                "<color=#F2CE86>Map</color>   <color=#E8A33D>M</color> opens the map: click a town for the fastest route. <color=#E8A33D>A / D</color> set the next switch yourself.\n\n" +
                "<color=#F2CE86>Yard</color>   At a station, arrange your wagons or lay the canyon track to open a shortcut.\n\n" +
                "<color=#F2CE86>Time Compass</color>   Hold <color=#E8A33D>R</color> to roll the train back up to 10 seconds - handy after overshooting a platform or a raid. It recharges slowly.",
                21, UIKit.Paper, TextAnchor.UpperLeft);
            body.lineSpacing = 1.1f;
            body.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(50f, 110f), new Vector2(-50f, -110f));
            var back = Btn(panel, "Back  [Esc]", Back, 24);
            back.GetComponent<RectTransform>().Box(new Vector2(0.5f, 0f), new Vector2(260f, 58f), new Vector2(0f, 30f));
        }

        private void BuildLeaderboard()
        {
            var panel = Modal("Leaderboard", new Vector2(720f, 720f), "LEADERBOARD", out _board);
            _boardList = UIKit.Label("List", panel, "", 26, UIKit.Paper, TextAnchor.UpperLeft);
            _boardList.lineSpacing = 1.25f;
            _boardList.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(80f, 110f), new Vector2(-80f, -120f));
            var back = Btn(panel, "Back  [Esc]", Back, 24);
            back.GetComponent<RectTransform>().Box(new Vector2(0.5f, 0f), new Vector2(260f, 58f), new Vector2(0f, 30f));
        }

        private void RefreshBoard()
        {
            var board = ScoreStore.Load();
            if (board.Count == 0)
            {
                _boardList.text = "No runs yet.\nFinish a run to put your name on the board.";
                return;
            }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < board.Count && i < ScoreStore.Keep; i++)
            {
                var e = board[i];
                string color = i == 0 ? UIKit.Hex(UIKit.Brass) : UIKit.Hex(UIKit.Paper);
                sb.Append("<color=#").Append(color).Append(">").Append((i + 1).ToString().PadLeft(2)).Append(".   $")
                  .Append(e.Score.ToString("N0").PadRight(10)).Append("</color>   <color=#").Append(UIKit.Hex(UIKit.Muted)).Append(">")
                  .Append(e.Name).Append("</color>\n");
            }
            _boardList.text = sb.ToString();
        }

        private void BuildPause()
        {
            var panel = Modal("Pause", new Vector2(520f, 460f), "PAUSED", out _pause);
            var column = UIKit.Rect("Buttons", panel).Place(Vector2.zero, Vector2.one, new Vector2(70f, 50f), new Vector2(-70f, -120f));
            UIKit.Column(column, 14f);
            Btn(column, "Resume  [Esc]", () => game.Resume(), 26, true).Size(height: 64f);
            Btn(column, "Restart Run", () => game.Restart(), 24).Size(height: 58f);
            Btn(column, "Main Menu", () => game.EnterMenu(), 24).Size(height: 58f);
            Btn(column, "Quit Game", () => game.QuitGame(), 24).Size(height: 58f);
        }

        private void BuildGameOver()
        {
            var panel = Modal("GameOver", new Vector2(900f, 660f), "SUNDOWN", out _over);
            _overTitle = panel.Find("Heading").GetComponent<Text>();
            _overVerdict = UIKit.Label("Verdict", panel, "", 38, UIKit.Brass, TextAnchor.UpperCenter, FontStyle.Bold);
            _overVerdict.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -160f), new Vector2(-30f, -100f));
            _overStats = UIKit.Label("Stats", panel, "", 26, UIKit.Paper, TextAnchor.UpperLeft);
            _overStats.lineSpacing = 1.3f;
            _overStats.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(110f, 200f), new Vector2(-90f, -190f));
            _overRank = UIKit.Label("Rank", panel, "", 24, UIKit.Muted, TextAnchor.MiddleCenter);
            _overRank.rectTransform.Place(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(30f, 110f), new Vector2(-30f, 160f));

            var row = UIKit.Rect("Buttons", panel).Box(new Vector2(0.5f, 0f), new Vector2(560f, 62f), new Vector2(0f, 34f));
            var layout = UIKit.Row(row, 20f);
            layout.childForceExpandWidth = true;
            Btn(row, "Run Again", () => game.StartRun(), 26, true);
            Btn(row, "Main Menu", () => game.EnterMenu(), 26);
        }

        private void BuildHud()
        {
            var hud = UIKit.Rect("HUD", _root).Fill();
            _hud = hud.gameObject;

            // Purse, top left.
            var purse = UIKit.Frame("Purse", hud, UIKit.Ink).rectTransform.Box(new Vector2(0f, 1f), new Vector2(420f, 136f), new Vector2(24f, -24f));
            Icon(purse, "icon_coin", new Vector2(0f, 1f), 66f, new Vector2(22f, -16f));
            _gold = UIKit.Label("Gold", purse, "$0", 54, UIKit.Brass, TextAnchor.UpperLeft, FontStyle.Bold);
            _gold.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(102f, 50f), new Vector2(-20f, -14f));
            _goal = UIKit.Label("Goal", purse, "", 20, UIKit.Muted, TextAnchor.LowerLeft);
            _goal.rectTransform.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(24f, 30f), new Vector2(-20f, 58f));
            _goalBar = UIKit.Bar("GoalBar", purse, UIKit.Brass);
            _goalBar.Root.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(24f, 16f), new Vector2(-24f, 24f));

            // Next step, under the purse.
            var guide = UIKit.Art("Guide", hud, "tape", new Color(0.92f, 0.86f, 0.71f)).rectTransform.Box(new Vector2(0f, 1f), new Vector2(474f, 88f), new Vector2(24f, -166f));
            _guideTitle = UIKit.Label("Title", guide, HelpText.GuideTitle, 15, UIKit.DarkInk, TextAnchor.UpperLeft, FontStyle.Bold).OnPaper();
            _guideTitle.color = new Color(0.62f, 0.16f, 0.1f);
            _guideTitle.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-12f, -7f));
            _guide = UIKit.Label("Text", guide, "", 20, UIKit.DarkInk, TextAnchor.UpperLeft, FontStyle.Bold).OnPaper();
            _guide.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-12f, -28f));

            // Clock, top centre.
            var clock = UIKit.Frame("Clock", hud, UIKit.Ink).rectTransform.Box(new Vector2(0.5f, 1f), new Vector2(380f, 70f), new Vector2(0f, -24f));
            Icon(clock, "icon_clock", new Vector2(0f, 0.5f), 78f, new Vector2(-34f, 2f));
            _clock = UIKit.Label("Time", clock, "", 28, UIKit.Paper, TextAnchor.MiddleCenter, FontStyle.Bold);
            _clock.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(36f, 16f), new Vector2(-12f, -8f));
            _dayBar = UIKit.Bar("DayBar", clock, new Color(0.95f, 0.75f, 0.4f));
            _dayBar.Root.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(50f, 13f), new Vector2(-24f, 23f));

            var alertBox = UIKit.Art("Alert", hud, "hud", new Color(0.05f, 0.03f, 0.02f, 0.8f));
            alertBox.rectTransform.Box(new Vector2(0.5f, 1f), new Vector2(820f, 56f), new Vector2(0f, -108f));
            _alert = UIKit.Label("Text", alertBox.transform, "", 26, UIKit.Paper, TextAnchor.MiddleCenter, FontStyle.Bold);
            _alert.rectTransform.Fill();
            alertBox.gameObject.SetActive(false);

            // Route, top right.
            var route = UIKit.Frame("Route", hud, UIKit.Ink).rectTransform.Box(new Vector2(1f, 1f), new Vector2(440f, 230f), new Vector2(-24f, -24f));
            _switchText = UIKit.Label("Switch", route, "", 17, UIKit.Muted, TextAnchor.UpperLeft);
            _switchText.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(22f, -204f), new Vector2(-14f, -158f));
            _nextName = UIKit.Label("Next", route, "", 28, UIKit.Paper, TextAnchor.UpperLeft, FontStyle.Bold);
            _nextName.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(22f, -56f), new Vector2(-20f, -14f));
            _nextDistance = UIKit.Label("Distance", route, "", 22, UIKit.Brass, TextAnchor.UpperLeft);
            _nextDistance.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(22f, -88f), new Vector2(-20f, -56f));
            _passengers = UIKit.Label("Passengers", route, "", 21, UIKit.Paper, TextAnchor.UpperLeft);
            _passengers.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -122f), new Vector2(-20f, -94f));
            _cargo = UIKit.Label("Cargo", route, "", 21, UIKit.Paper, TextAnchor.UpperLeft);
            _cargo.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -154f), new Vector2(-20f, -126f));
            Icon(route, "icon_person", new Vector2(0f, 1f), 30f, new Vector2(20f, -93f));
            Icon(route, "icon_crate", new Vector2(0f, 1f), 28f, new Vector2(21f, -126f));
            _cargoBar = UIKit.Bar("CargoBar", route, new Color(0.55f, 0.8f, 0.5f));
            _cargoBar.Root.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(22f, 16f), new Vector2(-22f, 24f));

            // Speed and compass, bottom left.
            var gauge = UIKit.Frame("Gauge", hud, UIKit.Ink).rectTransform.Box(Vector2.zero, new Vector2(400f, 150f), new Vector2(24f, 24f));
            var dial = UIKit.Art("Dial", gauge, "dial", UIKit.Ink).rectTransform.Box(Vector2.zero, new Vector2(196f, 196f), new Vector2(-8f, -8f));
            _needle = UIKit.Art("Needle", dial, "needle", Color.clear).rectTransform.Fill();
            _speed = UIKit.Label("Speed", gauge, "0", 44, UIKit.Paper, TextAnchor.UpperLeft, FontStyle.Bold);
            _speed.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(200f, -64f), new Vector2(-14f, -14f));
            _throttleBar = UIKit.Bar("Throttle", gauge, UIKit.Brass);
            _throttleBar.Root.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(200f, -80f), new Vector2(-24f, -68f));
            _compassLabel = UIKit.Label("CompassLabel", gauge, "TIME COMPASS  [R]", 17, UIKit.Muted, TextAnchor.LowerLeft);
            _compassLabel.rectTransform.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(200f, 36f), new Vector2(-14f, 60f));
            _compassBar = UIKit.Bar("Compass", gauge, new Color(0.45f, 0.75f, 1f));
            _compassBar.Root.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(200f, 20f), new Vector2(-24f, 32f));

            // Telegraph ticker, bottom centre.
            var ticker = UIKit.Art("Telegraph", hud, "tape", new Color(0.05f, 0.04f, 0.03f, 0.55f));
            bool paper = ticker.sprite != null;
            ticker.rectTransform.Box(new Vector2(0.5f, 0f), new Vector2(920f, 118f), new Vector2(0f, 24f));
            var head = UIKit.Label("Head", ticker.transform, "TELEGRAPH", 15, UIKit.Brass, TextAnchor.UpperLeft, FontStyle.Bold);
            head.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(18f, -26f), new Vector2(-18f, -6f));
            if (paper) { head.OnPaper(); head.color = new Color(0.62f, 0.16f, 0.1f); }
            for (int i = 0; i < _ticker.Length; i++)
            {
                _ticker[i] = UIKit.Label("Line" + i, ticker.transform, "", 20, UIKit.Paper, TextAnchor.MiddleLeft);
                if (paper) _ticker[i].OnPaper();
                float top = -26f - i * 28f;
                _ticker[i].rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(18f, top - 28f), new Vector2(-18f, top));
                _ticker[i].horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            // Controls, bottom right.
            var controls = UIKit.Frame("ControlsBox", hud, UIKit.Ink).rectTransform.Box(new Vector2(1f, 0f), new Vector2(470f, 80f), new Vector2(-24f, 24f));
            var help = UIKit.Label("Controls", controls,
                "[W/S] throttle   [Space] brake   [A/D] switch   [M] map\n[R] rewind   [C] camera   [Esc] pause", 18, UIKit.Paper, TextAnchor.MiddleCenter);
            help.rectTransform.Fill();
        }

        private static void Icon(Transform parent, string sprite, Vector2 anchor, float size, Vector2 offset) =>
            UIKit.Art("Icon", parent, sprite, Color.clear).rectTransform.Box(anchor, new Vector2(size, size), offset);

        private void BuildMarket()
        {
            var screen = UIKit.Rect("Market", _root).Fill();
            _market = screen.gameObject;
            UIKit.Gear(screen, true, 190f, new Vector2(0.5f, 0.5f), new Vector2(690f, -330f), -11f);
            var panel = UIKit.Frame("Panel", screen, UIKit.Panel).rectTransform.Box(new Vector2(0.5f, 0.5f), new Vector2(1400f, 660f), new Vector2(0f, -44f));

            _marketTitle = UIKit.Title("Title", panel, "", 42, UIKit.Brass, TextAnchor.UpperLeft);
            _marketTitle.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -80f), new Vector2(-400f, -20f));
            var sub = UIKit.Label("Sub", panel, "TRADING POST", 16, UIKit.Muted, TextAnchor.UpperRight, FontStyle.Bold);
            sub.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -60f), new Vector2(-36f, -30f));
            _marketReport = UIKit.Label("Report", panel, "", 21, UIKit.Paper, TextAnchor.UpperLeft);
            _marketReport.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(38f, -114f), new Vector2(-36f, -84f));
            _marketTags = UIKit.Label("Tags", panel, "", 19, UIKit.Muted, TextAnchor.UpperLeft);
            _marketTags.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(38f, -146f), new Vector2(-36f, -118f));

            // Column headers: the four sortable ones are buttons wired to MarketBoard.SortBy.
            var header = UIKit.Rect("Header", panel).Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -196f), new Vector2(-30f, -156f));
            UIKit.Row(header, 6f);
            _headers = new Text[4];
            _headers[0] = HeaderButton(header, "Cargo  ^", 250f, () => SortBy(MarketColumn.Name, 0));
            _headers[1] = HeaderButton(header, "Weight", 100f, () => SortBy(MarketColumn.Weight, 1));
            _headers[2] = HeaderButton(header, "Rarity", 120f, () => SortBy(MarketColumn.Rarity, 2));
            _headers[3] = HeaderButton(header, "Buy", 90f, () => SortBy(MarketColumn.Price, 3));
            HeaderLabel(header, "Sell", 90f);
            HeaderLabel(header, "Best elsewhere", 262f);
            HeaderLabel(header, "Hold", 70f);

            var list = UIKit.Rect("Rows", panel).Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -550f), new Vector2(-30f, -204f));
            UIKit.Column(list, 2f);

            int count = game != null ? game.CargoCount : 0;
            for (int c = 0; c < count; c++)
            {
                if (game.CargoDef(c) != null) continue;
                Debug.LogError("[Iron Caravan] Game Manager cargo slot " + c + " is empty. Run Iron Caravan > Build Demo Scene again.");
                count = 0;
            }
            _rows = new MarketRow[count];
            for (int c = 0; c < count; c++) _rows[c] = BuildRow(list, c);

            // Yard bar above the market.
            var yard = UIKit.Frame("YardBar", screen, UIKit.Panel).rectTransform.Box(new Vector2(0.5f, 0.5f), new Vector2(900f, 78f), new Vector2(0f, 328f));
            var yardRow = UIKit.Rect("Row", yard).Place(Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, -12f));
            UIKit.Row(yardRow, 14f).childForceExpandWidth = true;
            Btn(yardRow, "Shunting Yard", OpenYard, 22);
            _canyonButton = Btn(yardRow, "Lay Canyon Track", OpenCanyon, 22);
            Btn(yardRow, "Map  [M]", () => game.OpenMap(), 22);

            // Footer.
            var footer = UIKit.Rect("Footer", panel).Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(30f, 24f), new Vector2(-30f, 96f));
            UIKit.Row(footer, 10f);
            _marketGold = Stat(footer, "PURSE", 140f);
            _marketHold = Stat(footer, "HOLD", 150f);
            _marketSeats = Stat(footer, "SEATS", 100f);
            _autoLoadButton = Btn(footer, "Auto Load", () => { if (game.Session.AutoLoad() > 0) Play(SoundKit.Click, 0.7f); RefreshMarket(); }, 22).Size(width: 140f);
            _sellAllButton = Btn(footer, "Sell All", () => { if (game.Session.SellAll() > 0) Play(SoundKit.Coin, 0.8f); RefreshMarket(); }, 22).Size(width: 120f);
            _wagonButton = Btn(footer, "Buy Wagon", () => { if (game.BuyWagon()) Play(SoundKit.Coin, 0.8f); RefreshMarket(); }, 21).Size(width: 195f);
            _armorButton = Btn(footer, "Armor Plate", () => { if (game.BuyArmor()) Play(SoundKit.Coin, 0.8f); RefreshMarket(); }, 21).Size(width: 210f);
            _departButton = Btn(footer, "DEPART  [W]", () => game.Depart(), 24, true).Size(width: 185f);
        }

        private void BuildPanels()
        {
            var panel = Modal("Yard", new Vector2(1500f, 580f), "SHUNTING YARD", out var root);
            _yard = new YardPanel(panel, root, game, Back);
            root.SetActive(false);
            panel = Modal("Canyon", new Vector2(960f, 780f), "CANYON TRACK", out root);
            _canyon = new CanyonPanel(panel, root, game, Back);
            root.SetActive(false);
            panel = Modal("Map", new Vector2(1420f, 760f), "RAILWAY MAP", out root);
            _map = new MapPanel(panel, root, game, () => game.Resume());
            root.SetActive(false);
            panel = Modal("Briefing", new Vector2(1240f, 760f), HelpText.BriefingTitle, out root);
            _briefing = new BriefingPanel(panel, root, game, Click);
            root.SetActive(false);
        }

        private Text HeaderButton(Transform parent, string text, float width, UnityEngine.Events.UnityAction onClick)
        {
            var button = UIKit.Button(text, parent, text, onClick, 18);
            button.Size(width: width);
            var label = button.GetComponentInChildren<Text>();
            label.color = UIKit.Brass;
            label.fontStyle = FontStyle.Bold;
            return label;
        }

        private static void HeaderLabel(Transform parent, string text, float width)
        {
            var label = UIKit.Label(text, parent, text, 18, UIKit.Muted, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.Size(width: width);
        }

        private static Text Stat(Transform parent, string caption, float width)
        {
            var box = UIKit.Art(caption, parent, "inset", new Color(0f, 0f, 0f, 0.35f));
            box.Size(width: width);
            var cap = UIKit.Label("Caption", box.transform, caption, 14, UIKit.Muted, TextAnchor.UpperCenter, FontStyle.Bold);
            cap.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(0f, -6f));
            var value = UIKit.Label("Value", box.transform, "", 26, UIKit.Paper, TextAnchor.LowerCenter, FontStyle.Bold);
            value.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(0f, 8f), Vector2.zero);
            return value;
        }

        private MarketRow BuildRow(Transform parent, int cargo)
        {
            var def = game.CargoDef(cargo);
            var bg = UIKit.Image("Row" + cargo, parent, cargo % 2 == 0 ? new Color(1f, 1f, 1f, 0.04f) : new Color(0f, 0f, 0f, 0.15f));
            bg.Size(height: 41f); // eight rows fit above the footer
            var rt = bg.rectTransform;
            UIKit.Row(rt, 6f).padding = new RectOffset(10, 6, 2, 2);

            var row = new MarketRow { Root = rt };
            row.Name = Cell(rt, def.DisplayName, 240f, TextAnchor.MiddleLeft, UIKit.Paper, 22);
            Cell(rt, def.Weight.ToString("0.#") + " t", 100f, TextAnchor.MiddleCenter, UIKit.Muted, 20);
            Cell(rt, RarityName(def.Rarity), 120f, TextAnchor.MiddleCenter, RarityColor(def.Rarity), 19);
            row.Buy = Cell(rt, "", 90f, TextAnchor.MiddleCenter, UIKit.Paper, 22);
            row.Sell = Cell(rt, "", 90f, TextAnchor.MiddleCenter, UIKit.Paper, 22);
            row.Best = Cell(rt, "", 262f, TextAnchor.MiddleLeft, UIKit.Paper, 21);
            row.Held = Cell(rt, "", 70f, TextAnchor.MiddleCenter, UIKit.Brass, 24);

            row.BuyOne = Btn(rt, "+1", () => Trade(cargo, 1), 20).Size(width: 62f);
            row.BuyFive = Btn(rt, "+5", () => Trade(cargo, 5), 20).Size(width: 62f);
            row.SellOne = Btn(rt, "-1", () => Trade(cargo, -1), 20).Size(width: 62f);
            row.SellAll = Btn(rt, "Sell all", () => Trade(cargo, -9999), 18).Size(width: 92f);
            return row;
        }

        private static Text Cell(Transform parent, string text, float width, TextAnchor align, Color color, int size)
        {
            var label = UIKit.Label("Cell", parent, text, size, color, align);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.Size(width: width);
            return label;
        }

        private static string RarityName(int rarity)
        {
            switch (rarity)
            {
                case 0: return "Common";
                case 1: return "Regular";
                case 2: return "Uncommon";
                case 3: return "Rare";
                default: return "Exotic";
            }
        }

        private static Color RarityColor(int rarity) =>
            rarity >= 4 ? UIKit.Boom : rarity == 3 ? new Color(0.5f, 0.7f, 1f) : rarity == 2 ? UIKit.Good : UIKit.Muted;

        // ---- Misc -----------------------------------------------------------------------------
        private void Play(AudioClip clip, float volume)
        {
            if (_audio != null && clip != null) _audio.PlayOneShot(clip, volume);
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        private sealed class MarketRow
        {
            public RectTransform Root;
            public Text Name, Buy, Sell, Best, Held;
            public Button BuyOne, BuyFive, SellOne, SellAll;
        }
    }
}
