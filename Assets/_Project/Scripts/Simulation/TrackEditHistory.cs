using System;
using IronCaravan.Collections;

namespace IronCaravan.Simulation
{
    public interface IEditorCommand
    {
        void Execute();
        void Undo();
    }

    /// <summary>Undo/redo with two stacks. Do/Undo/Redo are O(1).</summary>
    public sealed class TrackEditHistory
    {
        private readonly ArrayStack<IEditorCommand> _undo = new(64);
        private readonly ArrayStack<IEditorCommand> _redo = new(64);

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public int UndoCount => _undo.Count;

        public void Do(IEditorCommand cmd)
        {
            cmd.Execute();
            _undo.Push(cmd);
            _redo.Clear(); // a new branch began
        }

        public void Undo()
        {
            if (_undo.TryPop(out var c)) { c.Undo(); _redo.Push(c); }
        }

        public void Redo()
        {
            if (_redo.TryPop(out var c)) { c.Execute(); _undo.Push(c); }
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }

    /// <summary>Grid of track pieces for the canyon puzzle. 0 = empty.</summary>
    public sealed class TrackMap
    {
        private readonly byte[] _cells;

        public TrackMap(int width, int height)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException();
            Width = width;
            Height = height;
            _cells = new byte[width * height];
        }

        public int Width { get; }
        public int Height { get; }

        public byte Get(int x, int y) => _cells[Index(x, y)];
        public void Set(int x, int y, byte piece) => _cells[Index(x, y)] = piece;

        public bool ContentEquals(TrackMap other)
        {
            if (other == null || other._cells.Length != _cells.Length) return false;
            for (int i = 0; i < _cells.Length; i++)
                if (_cells[i] != other._cells[i]) return false;
            return true;
        }

        public TrackMap Clone()
        {
            var copy = new TrackMap(Width, Height);
            Array.Copy(_cells, copy._cells, _cells.Length);
            return copy;
        }

        private int Index(int x, int y)
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) throw new ArgumentOutOfRangeException();
            return y * Width + x;
        }
    }

    /// <summary>Places (or clears with piece 0) one cell; remembers the previous piece for Undo.</summary>
    public sealed class PlaceTrackCommand : IEditorCommand
    {
        private readonly TrackMap _map;
        private readonly int _x, _y;
        private readonly byte _piece;
        private byte _previous;

        public PlaceTrackCommand(TrackMap map, int x, int y, byte piece)
        {
            _map = map;
            _x = x;
            _y = y;
            _piece = piece;
        }

        public void Execute()
        {
            _previous = _map.Get(_x, _y);
            _map.Set(_x, _y, _piece);
        }

        public void Undo() => _map.Set(_x, _y, _previous);
    }
}
