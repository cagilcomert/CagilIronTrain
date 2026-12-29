using UnityEngine;
using UnityEngine.UI;

namespace IronCaravan.Runtime.UI
{
    /// <summary>Shown before a run: who you are, the goal and the four steps of the game, in the chosen help language.</summary>
    public sealed class BriefingPanel
    {
        private static readonly string[] Icons = { "icon_crate", "dial", "icon_coin", "gear_brass" };

        private readonly GameManager _game;
        private readonly Text _heading, _story, _goal, _tip;
        private readonly Text[] _titles = new Text[4];
        private readonly Text[] _bodies = new Text[4];
        private readonly Button _start, _language;

        public GameObject Root { get; }

        public BriefingPanel(RectTransform panel, GameObject root, GameManager game, System.Action click)
        {
            _game = game;
            Root = root;
            _heading = panel.Find("Heading").GetComponent<Text>();

            _story = UIKit.Label("Story", panel, "", 21, UIKit.Paper, TextAnchor.UpperCenter);
            _story.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(80f, -170f), new Vector2(-80f, -78f));

            var plate = UIKit.Art("GoalPlate", panel, "tape", UIKit.PanelLight);
            plate.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(180f, -240f), new Vector2(-180f, -180f));
            _goal = UIKit.Label("Goal", plate.transform, "", 29, UIKit.DarkInk, TextAnchor.MiddleCenter, FontStyle.Bold).OnPaper();
            _goal.rectTransform.Fill();

            for (int i = 0; i < 4; i++)
            {
                var card = UIKit.Art("Step" + i, panel, "inset", new Color(0f, 0f, 0f, 0.35f)).rectTransform;
                card.Box(new Vector2(0.5f, 1f), new Vector2(270f, 310f), new Vector2((i - 1.5f) * 286f, -262f));
                UIKit.Art("Icon", card, Icons[i], Color.clear).rectTransform.Box(new Vector2(0.5f, 1f), new Vector2(96f, 96f), new Vector2(0f, -18f));
                _titles[i] = UIKit.Label("Title", card, "", 25, UIKit.Brass, TextAnchor.UpperCenter, FontStyle.Bold);
                _titles[i].rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -126f));
                _bodies[i] = UIKit.Label("Body", card, "", 20, UIKit.Paper, TextAnchor.UpperCenter);
                _bodies[i].rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16f, 8f), new Vector2(-16f, -166f));
            }

            _tip = UIKit.Label("Tip", panel, "", 20, UIKit.Muted, TextAnchor.MiddleCenter);
            _tip.rectTransform.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(40f, 116f), new Vector2(-40f, 170f));

            _language = UIKit.Button("Language", panel, "", () => { HelpText.Turkish = !HelpText.Turkish; click(); Refresh(); }, 21);
            ((RectTransform)_language.transform).Box(new Vector2(0.5f, 0f), new Vector2(320f, 64f), new Vector2(-180f, 36f));
            _start = UIKit.Button("Start", panel, "", () => { click(); _game.StartRun(); }, 28, true);
            ((RectTransform)_start.transform).Box(new Vector2(0.5f, 0f), new Vector2(320f, 64f), new Vector2(180f, 36f));
        }

        public void Refresh()
        {
            _heading.text = HelpText.BriefingTitle;
            _story.text = HelpText.BriefingStory;
            _goal.text = HelpText.BriefingGoal("$" + _game.GoalGold.ToString("N0"));
            for (int i = 0; i < 4; i++)
            {
                _titles[i].text = HelpText.StepTitle(i);
                _bodies[i].text = HelpText.StepBody(i);
            }
            _tip.text = HelpText.BriefingTip;
            _start.SetLabel(HelpText.BriefingStart);
            _language.SetLabel(HelpText.LanguageButton);
        }
    }
}
