using System;

namespace IronCaravan.Simulation
{
    /// <summary>
    /// The canyon track puzzle: lay rails around the rocks from the west edge to the east edge.
    /// A piece is a bit mask of the sides it touches. Every edit goes through TrackEditHistory, so undo and redo are O(1).
    /// IsSolved walks the rails once: O(width * height).
    /// </summary>
    public sealed class CanyonPuzzle
    {
        public const byte North = 1, East = 2, South = 4, West = 8;

        /// <summary>The six pieces of the palette: two straights, four corners.</summary>
        public static readonly byte[] Pieces =
        {
            East | West, North | South, North | East, South | East, South | West, North | West
        };

        private static readonly string[] Layout =
        {
            "....#....",
            "..#.#.#..",
            "..#...#..",
            "..###.#..",
            "....#.#..",
        };

        private readonly bool[] _rocks;
        private readonly TrackMap _map;
        private readonly TrackEditHistory _history = new TrackEditHistory();

        public CanyonPuzzle()
        {
            Width = Layout[0].Length;
            Height = Layout.Length;
            _map = new TrackMap(Width, Height);
            _rocks = new bool[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++) _rocks[y * Width + x] = Layout[y][x] == '#';
        }

        public int Width { get; }
        public int Height { get; }
        /// <summary>Row where the line enters on the left and leaves on the right (row 0 is the top).</summary>
        public int GateRow => 2;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        public bool IsRock(int x, int y) => _rocks[y * Width + x];
        public byte Piece(int x, int y) => _map.Get(x, y);

        /// <summary>Lays a piece, or clears the cell with 0. False on rock or when nothing would change.</summary>
        public bool Place(int x, int y, byte piece)
        {
            if (IsRock(x, y) || _map.Get(x, y) == piece) return false;
            _history.Do(new PlaceTrackCommand(_map, x, y, piece));
            return true;
        }

        public void Undo() => _history.Undo();
        public void Redo() => _history.Redo();

        public bool IsSolved()
        {
            int x = 0, y = GateRow;
            byte cameFrom = West;
            for (int step = 0; step < Width * Height; step++)
            {
                byte piece = _map.Get(x, y);
                if ((piece & cameFrom) == 0) return false; // rails do not meet
                byte exit = (byte)(piece & ~cameFrom);
                if (exit == East && x == Width - 1) return y == GateRow;

                if (exit == North) { y--; cameFrom = South; }
                else if (exit == South) { y++; cameFrom = North; }
                else if (exit == East) { x++; cameFrom = West; }
                else { x--; cameFrom = East; }
                if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
            }
            return false;
        }
    }
}
