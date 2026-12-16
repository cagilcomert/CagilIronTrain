using UnityEngine;

namespace IronCaravan.Runtime
{
    [CreateAssetMenu(menuName = "Iron Caravan/Cargo")]
    public sealed class CargoDefinition : ScriptableObject
    {
        [SerializeField] private int id;
        [SerializeField] private string displayName;
        [SerializeField, Min(0)] private int basePrice = 10;
        [SerializeField, Min(0.1f)] private float weight = 1f;
        [SerializeField, Range(0, 4)] private int rarity;
        [SerializeField] private Sprite icon;

        public int Id => id;
        public string DisplayName => displayName;
        public int BasePrice => basePrice;
        public float Weight => weight;
        public int Rarity => rarity;
        public Sprite Icon => icon;
    }
}
