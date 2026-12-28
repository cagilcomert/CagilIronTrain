using IronCaravan.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace IronCaravan.Runtime.UI
{
    /// <summary>The canyon track editor: pick a piece, click a cell. Ctrl+Z and Ctrl+Y walk through the edit history.</summary>
    public sealed class CanyonPanel
    {
        private const float CellSize = 78f;
        private static readonly Color Ground = new Color(0.5f, 0.38f, 0.25f);
        private static readonly Color Rock = new Color(0.17f, 0.13f, 0.1f);

        /// <summary>A track piece drawn as up to four arms from the middle of a cell.</summary>
        private sealed class Glyph
        {
            private readonly Image[] _arms = new Image[4]; // N, E, S, W like the bits of a piece

            public Glyph(Transform parent, float size)
            {
                for (int i = 0; i < 4; i++)
                {
                    // Every arm is the same stretch of rail, turned a quarter further around the middle of the cell.
                    _arms[i] = UIKit.Art("Arm" + i, parent, "rail", UIKit.Paper);
                    var rt = _arms[i].rectTransform;
                    rt.anchorMin = rt.anchorMax = Vector2.one * 0.5f;
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.sizeDelta = new Vector2(size * 0.42f, size * 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                    rt.localRotation = Quaternion.Euler(0f, 0f, -90f * i);
                }
            }

            public void Show(byte piece, Color color)
            {
                for (int i = 0; i < 4; i++)
                {
                    _arms[i].gameObject.SetActive((piece & (1 << i)) != 0);
                    _arms[i].color = color;
                }
            }
        }

        private readonly GameManager _game;
        private readonly Image[] _cells;
        private readonly Glyph[] _glyphs;
        private readonly Button[] _tools; // six pieces, then the eraser
        private readonly Button _undo, _redo;
        private readonly Text _status;
        private readonly int _width, _height;
        private int _tool;

        public GameObject Root { get; }

        public CanyonPanel(RectTransform panel, GameObject root, GameManager game, System.Action close)
        {
            _game = game;
            Root = root;
            _width = game.Canyon.Width;
            _height = game.Canyon.Height;

            var hint = UIKit.Label("Hint", panel, "Join the two gates around the rocks. The canyon line is a real shortcut.", 20, UIKit.Muted, TextAnchor.UpperCenter);
            hint.rectTransform.Place(new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -122f), new Vector2(-30f, -88f));

            var gridSize = new Vector2(_width * CellSize, _height * CellSize);
            var grid = UIKit.Rect("Grid", panel).Box(new Vector2(0.5f, 1f), gridSize, new Vector2(0f, -136f));
            _cells = new Image[_width * _height];
            _glyphs = new Glyph[_cells.Length];
            for (int y = 0; y < _height; y++)
                for (int x = 0; x < _width; x++)
                {
                    int cx = x, cy = y, i = y * _width + x;
                    bool rock = game.Canyon.IsRock(x, y);
                    _cells[i] = UIKit.Art("Cell" + x + "_" + y, grid, rock ? "tile_rock" : "tile_ground", rock ? Rock : Ground, true);
                    _cells[i].rectTransform.Box(new Vector2(0f, 1f), Vector2.one * (CellSize - 4f), new Vector2(x * CellSize + 2f, -y * CellSize - 2f));
                    var button = _cells[i].gameObject.AddComponent<Button>();
                    button.navigation = new Navigation { mode = Navigation.Mode.None }; // keyboard stays with the train
                    button.onClick.AddListener(() => Click(cx, cy));
                    _glyphs[i] = new Glyph(_cells[i].transform, CellSize - 4f);
                }

            float gateY = -(game.Canyon.GateRow + 0.5f) * CellSize + gridSize.y * 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                var gate = UIKit.Image("Gate", grid, UIKit.Brass);
                gate.rectTransform.Place(Vector2.one * 0.5f, Vector2.one * 0.5f,
                    new Vector2(side * (gridSize.x * 0.5f + 20f) - 18f, gateY - 7f), new Vector2(side * (gridSize.x * 0.5f + 20f) + 18f, gateY + 7f));
            }

            var bar = UIKit.Rect("Tools", panel).Box(new Vector2(0.5f, 0f), new Vector2(7 * 74f, 66f), new Vector2(0f, 144f));
            UIKit.Row(bar, 8f);
            _tools = new Button[CanyonPuzzle.Pieces.Length + 1];
            for (int t = 0; t < _tools.Length; t++)
            {
                int tool = t;
                bool eraser = t == CanyonPuzzle.Pieces.Length;
                _tools[t] = UIKit.Button("Tool" + t, bar, eraser ? "Erase" : "", () => { _tool = tool; _game.UiClick(); Refresh(); }, 16);
                _tools[t].Size(width: 66f);
                if (!eraser) new Glyph(_tools[t].transform, 48f).Show(CanyonPuzzle.Pieces[t], UIKit.Paper);
            }

            _status = UIKit.Label("Status", panel, "", 22, UIKit.Paper, TextAnchor.MiddleCenter, FontStyle.Bold);
            _status.rectTransform.Place(Vector2.zero, new Vector2(1f, 0f), new Vector2(30f, 98f), new Vector2(-30f, 136f));

            var buttons = UIKit.Rect("Buttons", panel).Box(new Vector2(0.5f, 0f), new Vector2(760f, 58f), new Vector2(0f, 28f));
            UIKit.Row(buttons, 16f).childForceExpandWidth = true;
            _undo = UIKit.Button("Undo", buttons, "Undo  [Ctrl+Z]", Undo, 21);
            _redo = UIKit.Button("Redo", buttons, "Redo  [Ctrl+Y]", Redo, 21);
            UIKit.Button("Close", buttons, "Back  [Esc]", () => close(), 21, true);
        }

        /// <summary>Keyboard shortcuts; called while the screen is open.</summary>
        public void Tick()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.ctrlKey.isPressed) return;
            if (Pressed(keyboard, "z")) Undo();
            else if (Pressed(keyboard, "y")) Redo();
        }

        public void Refresh()
        {
            var puzzle = _game.Canyon;
            bool open = _game.CanyonOpen;
            for (int y = 0; y < _height; y++)
                for (int x = 0; x < _width; x++)
                {
                    int i = y * _width + x;
                    _glyphs[i].Show(puzzle.Piece(x, y), open ? UIKit.Good : Color.white);
                }
            for (int t = 0; t < _tools.Length; t++) _tools[t].targetGraphic.transform.localScale = Vector3.one * (t == _tool ? 1.12f : 0.92f);
            _undo.interactable = puzzle.CanUndo && !open;
            _redo.interactable = puzzle.CanRedo && !open;
            _status.text = open ? "<color=#" + UIKit.Hex(UIKit.Good) + ">THE CANYON LINE IS OPEN</color>" : "Pick a piece, then click a cell";
        }

        private void Click(int x, int y)
        {
            if (_game.CanyonOpen) return;
            byte piece = _tool < CanyonPuzzle.Pieces.Length ? CanyonPuzzle.Pieces[_tool] : (byte)0;
            if (_game.Canyon.Place(x, y, piece)) Changed();
        }

        private void Undo()
        {
            if (_game.CanyonOpen || !_game.Canyon.CanUndo) return;
            _game.Canyon.Undo();
            Changed();
        }

        private void Redo()
        {
            if (_game.CanyonOpen || !_game.Canyon.CanRedo) return;
            _game.Canyon.Redo();
            Changed();
        }

        private void Changed()
        {
            _game.UiClick();
            if (_game.Canyon.IsSolved()) _game.OpenCanyon();
            Refresh();
        }

        /// <summary>Looks the key up by the letter printed on it, so Z and Y are right on every keyboard layout.</summary>
        private static bool Pressed(Keyboard keyboard, string letter)
        {
            var key = keyboard.FindKeyOnCurrentKeyboardLayout(letter);
            return key != null && key.wasPressedThisFrame;
        }
    }
}
