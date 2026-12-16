using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>One bandit wave; waves are fed one by one through a RingQueue.</summary>
    [CreateAssetMenu(menuName = "Iron Caravan/Bandit Wave")]
    public sealed class WaveDefinition : ScriptableObject
    {
        [SerializeField] private GameObject banditPrefab;
        [SerializeField, Min(1)] private int count = 3;
        [SerializeField, Min(0f)] private float spawnInterval = 0.75f;
        [SerializeField, Min(0f)] private float delayBeforeWave = 5f;

        public GameObject BanditPrefab => banditPrefab;
        public int Count => count;
        public float SpawnInterval => spawnInterval;
        public float DelayBeforeWave => delayBeforeWave;
    }
}
