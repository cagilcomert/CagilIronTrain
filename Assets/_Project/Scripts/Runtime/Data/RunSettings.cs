using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Every balance number of a run in one asset: money, time, and how often things happen. Never written at runtime.</summary>
    [CreateAssetMenu(menuName = "Iron Caravan/Run Settings")]
    public sealed class RunSettings : ScriptableObject
    {
        [Header("Run")]
        [SerializeField, Min(30f)] private float dayLength = 300f;
        [SerializeField, Min(0)] private int startGold = 300;
        [SerializeField, Min(1)] private int goalGold = 4000;
        [SerializeField, Min(1)] private int seats = 12;

        [Header("How long things last (seconds)")]
        [SerializeField, Min(1f)] private float stormSeconds = 40f;
        [SerializeField, Min(1f)] private float boomSeconds = 60f;
        [SerializeField, Min(1f)] private float banditWarningSeconds = 10f;
        [SerializeField, Min(1f)] private float lootSeconds = 45f;

        [Header("First time in a run: earliest, latest second")]
        [SerializeField] private Vector2 firstVip = new Vector2(20f, 30f);
        [SerializeField] private Vector2 firstBoom = new Vector2(30f, 45f);
        [SerializeField] private Vector2 firstStorm = new Vector2(50f, 75f);
        [SerializeField] private Vector2 firstBandits = new Vector2(70f, 95f);

        [Header("Then again after: shortest, longest wait")]
        [SerializeField] private Vector2 nextVip = new Vector2(40f, 60f);
        [SerializeField] private Vector2 nextBoom = new Vector2(45f, 70f);
        [SerializeField] private Vector2 nextStorm = new Vector2(60f, 90f);
        [SerializeField] private Vector2 nextBandits = new Vector2(55f, 80f);

        public float DayLength => dayLength;
        public int StartGold => startGold;
        public int GoalGold => goalGold;
        public int Seats => seats;

        /// <summary>A plain copy for the simulation, which knows nothing about Unity assets.</summary>
        public EventTimings Timings() => new EventTimings
        {
            StormSeconds = stormSeconds,
            BoomSeconds = boomSeconds,
            BanditWarningSeconds = banditWarningSeconds,
            LootSeconds = lootSeconds,
            FirstVip = Range(firstVip),
            FirstBoom = Range(firstBoom),
            FirstStorm = Range(firstStorm),
            FirstBandits = Range(firstBandits),
            NextVip = Range(nextVip),
            NextBoom = Range(nextBoom),
            NextStorm = Range(nextStorm),
            NextBandits = Range(nextBandits),
        };

        private static TimeRange Range(Vector2 v) => new TimeRange(v.x, v.y);
    }
}
