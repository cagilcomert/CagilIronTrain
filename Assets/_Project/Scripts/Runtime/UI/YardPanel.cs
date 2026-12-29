using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace IronCaravan.Runtime.UI
{
    /// <summary>Shunting yard: the train as a row of cards. Auto-Arrange, the turntable and moving one wagon relink the list.</summary>
    public sealed class YardPanel
    {
        private const int MaxCards = 12;

        private sealed class Card
        {
            public GameObject Root;
            public Image Back;
            public Text Name, Load;
            public Button Forward;
            public Image Coupling; // to the next card
        }

        private readonly GameManager _game;
        private readonly Card[] _cards = new Card[MaxCards];
        private readonly Text _hint;

        public GameObject Root { get; }

        public YardPanel(RectTransform panel, GameObject root, GameManager game, System.Action close)
        {
            _game = game;
            Root = root;

            var row = UIKit.Rect("Train", panel).Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -330f), new Vector2(-30f, -120f));
            UIKit.Row(row, 0f).childAlignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < MaxCards; i++) _cards[i] = BuildCard(row, i);

            _hint = UIKit.Label("Hint", panel, "", 20, UIKit.Paper, TextAnchor.UpperCenter);
            _hint.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(60f, -450f), new Vector2(-60f, -350f));

            var buttons = UIKit.Rect("Buttons", panel).Box(new Vector2(0.5f, 0f), new Vector2(900f, 60f), new Vector2(0f, 30f));
            UIKit.Row(buttons, 18f).childForceExpandWidth = true;
            UIKit.Button("Arrange", buttons, "Auto-Arrange", () => { _game.Train.AutoArrange(); Changed(); }, 24, true);
            UIKit.Button("Turn", buttons, "Turntable", () => { _game.Train.TurnWagons(); Changed(); }, 24);
            UIKit.Button("Close", buttons, "Back  [Esc]", () => close(), 24);
        }

        public void Refresh()
        {
            int i = 0, weak = 0;
            var chain = _game.Train.Chain;
            for (var n = chain.Locomotive; n != null && i < MaxCards; n = n.Next, i++)
            {
                var card = _cards[i];
                var wagon = n.Value;
                card.Root.SetActive(true);
                card.Name.text = _game.Train.NameOf(wagon);
                card.Load.text = i == 0 ? "locomotive" : wagon.Capacity + " t" + (wagon.Armored ? "\n<color=#" + UIKit.Hex(UIKit.Good) + ">ARMORED</color>" : "");
                card.Back.color = i == 0 ? new Color(1f, 0.72f, 0.5f) : wagon.Armored ? new Color(0.62f, 0.95f, 0.72f) : Color.white;
                card.Forward.gameObject.SetActive(i > 0);
                card.Forward.interactable = i > 1;
                bool isWeak = TrainChain.IsWeak(n);
                if (isWeak) weak++;
                card.Coupling.gameObject.SetActive(n.Next != null);
                card.Coupling.color = isWeak ? UIKit.Bad : UIKit.Good;
            }
            for (; i < MaxCards; i++) _cards[i].Root.SetActive(false);

            _hint.text = (weak == 0
                    ? "<color=#" + UIKit.Hex(UIKit.Good) + ">Every coupling is guarded. Bandits cannot cut this train.</color>"
                    : "Bandits can cut the <color=#" + UIKit.Hex(UIKit.Bad) + ">red</color> couplings. An armored wagon guards the couplings on both of its sides.") +
                "\nAuto-Arrange puts the biggest wagons in front, so a cut near the tail costs less.";
        }

        private void Changed()
        {
            _game.UiClick();
            Refresh();
        }

        private Card BuildCard(RectTransform parent, int index)
        {
            var root = UIKit.Rect("Card" + index, parent);
            root.Size(width: 152f, height: 200f);
            var card = new Card { Root = root.gameObject };

            card.Coupling = UIKit.Image("Coupling", root, UIKit.Good);
            card.Coupling.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, -6f), new Vector2(12f, 6f));
            card.Back = UIKit.Art("Back", root, "hud", UIKit.PanelLight);
            card.Back.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));

            card.Name = UIKit.Label("Name", card.Back.transform, "", 17, UIKit.Paper, TextAnchor.UpperCenter, FontStyle.Bold);
            card.Name.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(18f, 100f), new Vector2(-18f, -22f));
            card.Load = UIKit.Label("Load", card.Back.transform, "", 17, UIKit.Muted, TextAnchor.MiddleCenter);
            card.Load.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16f, 56f), new Vector2(-16f, -88f));
            card.Forward = UIKit.Button("Forward", card.Back.transform, "< move", () => { if (_game.Train.MoveForward(index)) Changed(); }, 17);
            ((RectTransform)card.Forward.transform).Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(18f, 18f), new Vector2(-18f, 52f));
            return card;
        }
    }
}
