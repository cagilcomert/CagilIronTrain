using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace IronCaravan.Runtime.UI
{
    /// <summary>The railway map: every line, the storm, the train, the fastest route to a clicked town and the five best trades.</summary>
    public sealed class MapPanel
    {
        private const float Width = 900f, Height = 540f;
        private const int TradeCount = 5;
        private static readonly Color LineColor = new Color(0.36f, 0.25f, 0.16f);
        private static readonly Color ClosedColor = new Color(0.36f, 0.25f, 0.16f, 0.25f);
        private static readonly Color RouteColor = new Color(0.72f, 0.13f, 0.08f);
        private static readonly Color StormColor = new Color(0.93f, 0.52f, 0.1f);

        private readonly GameManager _game;
        private readonly RectTransform _chart;
        private readonly Image[][] _lines;
        private readonly Button[] _towns;
        private readonly RectTransform _train, _lost;
        private readonly Text _route, _trades;
        private readonly Trade[] _top = new Trade[TradeCount];
        private readonly Vector2 _center;
        private readonly float _scale;

        public GameObject Root { get; }

        public MapPanel(RectTransform panel, GameObject root, GameManager game, System.Action close)
        {
            _game = game;
            Root = root;
            var track = game.Track;

            _chart = UIKit.Art("Chart", panel, "paper", new Color(0.85f, 0.77f, 0.6f)).rectTransform.Box(new Vector2(0f, 1f), new Vector2(Width, Height), new Vector2(40f, -110f));

            // Fit the loop into the chart.
            Vector2 min = Vector2.one * float.MaxValue, max = Vector2.one * float.MinValue;
            const int samples = 72;
            for (int i = 0; i < samples; i++)
            {
                var p = Flat(track.PointOnMain(track.MainLength * i / samples));
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            _center = (min + max) * 0.5f;
            var size = max - min;
            _scale = Mathf.Min((Width - 220f) / Mathf.Max(1f, size.x), (Height - 130f) / Mathf.Max(1f, size.y));

            var map = game.Map;
            _lines = new Image[map.Network.LineCount][];
            for (int l = 0; l < map.MainLines; l++)
            {
                var line = map.Network.Line(l);
                int steps = Mathf.Max(1, Mathf.CeilToInt(line.Length / 6f));
                var points = new Vector3[steps + 1];
                for (int i = 0; i <= steps; i++) points[i] = track.PointOnMain(map.NodeMain(line.From) + line.Length * i / steps);
                _lines[l] = Polyline(points);
            }
            for (int b = 0; b < track.BranchCount; b++) _lines[map.MainLines + b] = Polyline(track.BranchPoints(b));

            _lost = Marker("LostWagons", UIKit.Bad, 24f);
            _train = Marker("Train", UIKit.Brass, 30f);

            _towns = new Button[game.StationCount];
            for (int i = 0; i < _towns.Length; i++)
            {
                int station = i;
                var p = ToChart(track.PointOnMain(game.Station(i).MainDistance));
                var button = UIKit.Button("Town" + i, _chart, game.Station(i).DisplayName, () => { _game.SetTarget(station); Refresh(); }, 19);
                var rt = (RectTransform)button.transform;
                rt.Box(new Vector2(0.5f, 0.5f), new Vector2(150f, 40f), new Vector2(p.x, p.y + (p.y >= 0f ? 36f : -36f)));
                _towns[i] = button;
            }

            _route = UIKit.Label("Route", panel, "", 21, UIKit.Paper, TextAnchor.UpperLeft);
            _route.rectTransform.Box(new Vector2(1f, 1f), new Vector2(400f, 230f), new Vector2(-36f, -110f));
            _route.lineSpacing = 1.15f;
            _trades = UIKit.Label("Trades", panel, "", 19, UIKit.Paper, TextAnchor.UpperLeft);
            _trades.rectTransform.Box(new Vector2(1f, 1f), new Vector2(400f, 300f), new Vector2(-36f, -350f));
            _trades.lineSpacing = 1.2f;

            var clear = UIKit.Button("Clear", panel, "Clear route", () => { _game.ClearTarget(); Refresh(); }, 22);
            ((RectTransform)clear.transform).Box(new Vector2(0.5f, 0f), new Vector2(220f, 54f), new Vector2(-130f, 26f));
            var back = UIKit.Button("Close", panel, "Close  [M]", () => close(), 22, true);
            ((RectTransform)back.transform).Box(new Vector2(0.5f, 0f), new Vector2(220f, 54f), new Vector2(130f, 26f));
        }

        public void Refresh()
        {
            var session = _game.Session;
            var map = _game.Map;
            if (session == null) return;

            for (int l = 0; l < _lines.Length; l++)
            {
                bool route = map.IsOnRoute(l), closed = map.Network.Line(l).Closed, storm = map.Network.StormLine == l;
                Color color = closed ? ClosedColor : route ? RouteColor : storm ? StormColor : LineColor;
                float thick = route ? 9f : storm ? 8f : 5f;
                foreach (var segment in _lines[l])
                {
                    segment.color = route && storm ? Color.Lerp(RouteColor, StormColor, 0.5f) : color;
                    segment.rectTransform.sizeDelta = new Vector2(segment.rectTransform.sizeDelta.x, thick);
                }
            }

            _train.anchoredPosition = ToChart(_game.TrainPosition);
            _lost.gameObject.SetActive(_game.Train.HasLostWagons);
            if (_game.Train.HasLostWagons) _lost.anchoredPosition = ToChart(_game.LostWagonPosition);

            for (int i = 0; i < _towns.Length; i++)
            {
                _towns[i].interactable = i != session.DockedStation;
                _towns[i].SetLabel(i == _game.Target ? "> " + session.StationName(i) : session.StationName(i));
            }

            _route.text = RouteText(session, map);
            int n = session.TopTrades(TradeCount, _top);
            var sb = new System.Text.StringBuilder("<color=#" + UIKit.Hex(UIKit.Brass) + ">BEST TRADES NOW</color>\n");
            for (int i = 0; i < n; i++)
                sb.Append(i + 1).Append(".  <color=#F2CE86>").Append(session.Cargo(_top[i].Cargo).Name).Append("</color>  <color=#").Append(UIKit.Hex(UIKit.Good)).Append(">+$")
                  .Append(_top[i].ProfitPerTon.ToString("0")).Append(" / t</color>\n     <size=16>").Append(session.StationName(_top[i].From)).Append("  to  ").Append(session.StationName(_top[i].To)).Append("</size>\n");
            _trades.text = sb.ToString();
        }

        private string RouteText(CaravanSession session, RailMap map)
        {
            string storm = map.Network.StormLine >= 0
                ? "\n<color=#" + UIKit.Hex(StormColor) + ">Storm:</color> " + map.Network.Line(map.Network.StormLine).Name + "  (" + Mathf.CeilToInt(session.StormTimeLeft) + " s)"
                : "\n<color=#" + UIKit.Hex(UIKit.Muted) + ">No storm on the lines.</color>";
            string head = "<color=#" + UIKit.Hex(UIKit.Brass) + ">ROUTE</color>\n";
            if (_game.Target < 0) return head + "Click a town: the fastest way is drawn and the switches are set for you." + storm;

            string via = "main line";
            for (int b = 0; b < _game.Track.BranchCount; b++)
                if (map.RouteTakesBranch(b)) via = _game.Track.BranchName(b);
            return head + "To <color=#F2CE86>" + session.StationName(_game.Target) + "</color>\nFastest: " + Mathf.CeilToInt(map.RouteCost / _game.FullSpeed) + " s, " + map.RouteLines + " lines\nVia: " + via +
                   "\nFewest lines possible: " + map.FewestLines + storm;
        }

        // ---- Drawing --------------------------------------------------------------------------
        private Image[] Polyline(Vector3[] world)
        {
            var images = new Image[world.Length - 1];
            for (int i = 0; i < images.Length; i++)
            {
                Vector2 a = ToChart(world[i]), b = ToChart(world[i + 1]), d = b - a;
                var image = UIKit.Image("Rail", _chart, LineColor);
                image.rectTransform.Box(new Vector2(0.5f, 0.5f), new Vector2(d.magnitude + 3f, 5f), (a + b) * 0.5f);
                image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                images[i] = image;
            }
            return images;
        }

        private RectTransform Marker(string name, Color color, float size)
        {
            var image = UIKit.Art(name, _chart, "marker", color);
            image.color = color;
            var rt = image.rectTransform.Box(new Vector2(0.5f, 0.5f), new Vector2(size, size), Vector2.zero);
            return rt;
        }

        private static Vector2 Flat(Vector3 world) => new Vector2(world.x, world.z);
        private Vector2 ToChart(Vector3 world) => (Flat(world) - _center) * _scale;
    }
}
