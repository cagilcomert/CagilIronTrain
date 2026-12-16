using UnityEngine;

namespace IronCaravan.Runtime
{
    public enum WagonKind { Locomotive, Cargo, Passenger, Armored, Tanker }

    /// <summary>Shared, designer-editable wagon data. Never write to it at runtime: use WagonState.</summary>
    [CreateAssetMenu(menuName = "Iron Caravan/Wagon")]
    public sealed class WagonDefinition : ScriptableObject
    {
        [SerializeField] private int id;
        [SerializeField] private string displayName;
        [SerializeField] private WagonKind kind;
        [SerializeField, Min(1)] private float mass = 12f;
        [SerializeField] private int capacity = 20;
        [SerializeField] private GameObject prefab;

        public int Id => id;
        public string DisplayName => displayName;
        public WagonKind Kind => kind;
        public float Mass => mass;
        public int Capacity => capacity;
        public GameObject Prefab => prefab;
    }
}
