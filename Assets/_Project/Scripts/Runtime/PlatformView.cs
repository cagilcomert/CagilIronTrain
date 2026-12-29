using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Draws one platform line: figures stand in boarding order, step forward when the front leaves, and walk
    /// to the wagon door when they board. Presentation only: who is next is decided by the PlatformQueue.
    /// Figures come from an ObjectPool. All positions are local to the station (z = along the track).
    /// </summary>
    public sealed class PlatformView : MonoBehaviour
    {
        public const int MaxFigures = 24;

        private const float WalkSpeed = 3f;
        private const float BoardSpeed = 4.5f;
        private const float FloorY = 0.6f;
        private const float LineX = 2.9f, RowGap = 0.9f;  // distance from the rails; a second row starts when the first is full
        private const float HeadZ = -6f, SlotGap = 1.2f;
        private const int SlotsPerRow = 9;
        private const float EdgeX = 1.95f, TrainX = 0.4f;
        private const float MaxDoorZ = 9.5f;

        private enum Step { InLine, Leaving, ToEdge, ToDoor, IntoTrain }

        private struct Figure
        {
            public int PassengerId;
            public bool Vip;
            public bool Seen;
            public Step Step;
            public GameObject Go;
            public Transform Transform;
            public Vector3 Position; // without the walking bob
            public Vector3 Target;
            public float DoorZ;
        }

        private readonly Figure[] _figures = new Figure[MaxFigures];
        private int _count;
        private ObjectPool _regular, _vip;
        private float _side = 1f; // which side of the rails the platform is on

        /// <summary>True while someone is still on the way to the train.</summary>
        public bool IsBoarding
        {
            get
            {
                for (int i = 0; i < _count; i++) if (_figures[i].Step >= Step.ToEdge) return true;
                return false;
            }
        }

        /// <summary>Looks over the train, under the canopy roof, at the whole line.</summary>
        public Vector3 CameraPosition => transform.TransformPoint(new Vector3(_side * -6f, 7.5f, -1.5f));
        public Vector3 CameraLook => transform.TransformPoint(new Vector3(_side * 2.2f, 1.2f, -1.8f));

        /// <summary>Uses the figures placed in the scene as templates: 0 = regular coat, 3 = red VIP coat.</summary>
        public void Build(GameObject[] templates)
        {
            if (templates == null || templates.Length == 0 || templates[0] == null) return;
            _side = templates[0].transform.localPosition.x >= 0f ? 1f : -1f;
            for (int i = 0; i < templates.Length; i++)
                if (templates[i] != null) templates[i].SetActive(false);

            _regular = ObjectPool.Create(gameObject, templates[0], 8);
            _vip = templates.Length > 3 && templates[3] != null ? ObjectPool.Create(gameObject, templates[3], 2) : _regular;
        }

        /// <summary>
        /// Matches the figures to the line (already in boarding order). New passengers walk in, or appear in place
        /// when <paramref name="instant"/>; those who gave up walk away. O(n * m), both under 24, zero allocation.
        /// </summary>
        public void Sync(Passenger[] line, int count, bool instant)
        {
            if (_regular == null) return;
            for (int i = 0; i < _count; i++) _figures[i].Seen = false;

            for (int slot = 0; slot < count; slot++)
            {
                int f = Find(line[slot].Id);
                if (f < 0) f = Add(line[slot], instant ? SlotPosition(slot) : Entrance);
                if (f < 0) continue; // platform is full of figures
                _figures[f].Seen = true;
                _figures[f].Target = SlotPosition(slot);
            }

            for (int i = 0; i < _count; i++)
            {
                if (_figures[i].Seen || _figures[i].Step != Step.InLine) continue;
                _figures[i].Step = Step.Leaving;
                _figures[i].Target = Entrance;
            }
        }

        /// <summary>Sends this passenger's figure to the wagon door at <paramref name="doorZ"/> along the platform.</summary>
        public void Board(Passenger passenger, float doorZ)
        {
            if (_regular == null) return;
            int f = Find(passenger.Id);
            if (f < 0) f = Add(passenger, Entrance);
            if (f < 0) return;
            _figures[f].Step = Step.ToEdge;
            _figures[f].Target = new Vector3(_side * EdgeX, FloorY, _figures[f].Position.z);
            _figures[f].DoorZ = Mathf.Clamp(doorZ, -MaxDoorZ, MaxDoorZ);
        }

        /// <summary>The train is leaving: whoever is still walking to it is on board now.</summary>
        public void FinishBoarding()
        {
            for (int i = _count - 1; i >= 0; i--)
                if (_figures[i].Step >= Step.ToEdge) RemoveAt(i);
        }

        public void Clear()
        {
            for (int i = _count - 1; i >= 0; i--) RemoveAt(i);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            for (int i = _count - 1; i >= 0; i--)
            {
                ref var f = ref _figures[i];
                Vector3 to = f.Target - f.Position;
                float speed = f.Step >= Step.ToEdge ? BoardSpeed : WalkSpeed;
                f.Position = Vector3.MoveTowards(f.Position, f.Target, speed * dt);
                bool arrived = (f.Target - f.Position).sqrMagnitude < 1e-6f;

                if (arrived && f.Step != Step.InLine)
                {
                    if (f.Step == Step.ToEdge)
                    {
                        f.Step = Step.ToDoor;
                        f.Target = new Vector3(_side * EdgeX, FloorY, f.DoorZ);
                    }
                    else if (f.Step == Step.ToDoor)
                    {
                        f.Step = Step.IntoTrain;
                        f.Target = new Vector3(_side * TrainX, FloorY, f.DoorZ);
                    }
                    else
                    {
                        RemoveAt(i);
                        continue;
                    }
                }

                // Small hop while walking; face the way we go, or the front of the line when standing.
                Vector3 shown = f.Position;
                if (!arrived) shown.y += Mathf.Abs(Mathf.Sin((Time.time + f.PassengerId * 0.37f) * 9f)) * 0.1f;
                f.Transform.localPosition = shown;
                Vector3 facing = arrived ? Vector3.back : to;
                facing.y = 0f;
                if (facing.sqrMagnitude > 1e-6f)
                    f.Transform.localRotation = Quaternion.Slerp(f.Transform.localRotation, Quaternion.LookRotation(facing), 1f - Mathf.Exp(-12f * dt));
            }
        }

        private Vector3 Entrance => new Vector3(_side * 5.1f, FloorY, 0.9f); // in front of the station door

        private Vector3 SlotPosition(int slot) =>
            new Vector3(_side * (LineX + slot / SlotsPerRow * RowGap), FloorY, HeadZ + slot % SlotsPerRow * SlotGap);

        /// <summary>Index of the figure standing in line for this passenger, or -1.</summary>
        private int Find(int passengerId)
        {
            for (int i = 0; i < _count; i++)
                if (_figures[i].PassengerId == passengerId && _figures[i].Step == Step.InLine) return i;
            return -1;
        }

        private int Add(Passenger passenger, Vector3 position)
        {
            if (_count == MaxFigures) return -1;
            var go = (passenger.IsVip ? _vip : _regular).Get();
            go.transform.localPosition = position;
            go.transform.localScale = Vector3.one * (passenger.IsVip ? 1.15f : 1f);
            _figures[_count] = new Figure
            {
                PassengerId = passenger.Id,
                Vip = passenger.IsVip,
                Step = Step.InLine,
                Go = go,
                Transform = go.transform,
                Position = position,
                Target = position
            };
            return _count++;
        }

        private void RemoveAt(int i)
        {
            (_figures[i].Vip ? _vip : _regular).Release(_figures[i].Go);
            _figures[i] = _figures[--_count];
            _figures[_count] = default;
        }
    }
}
