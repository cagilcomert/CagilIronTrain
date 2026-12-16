using UnityEngine;

namespace IronCaravan.Runtime
{
    [CreateAssetMenu(menuName = "Iron Caravan/Station")]
    public sealed class StationDefinition : ScriptableObject
    {
        [SerializeField] private int stationId;
        [SerializeField] private string displayName;
        [SerializeField] private Vector2 mapPosition;
        [SerializeField, Min(1)] private int platformCapacity = 24;
        [SerializeField] private CargoDefinition[] goodsForSale;

        public int StationId => stationId;
        public string DisplayName => displayName;
        public Vector2 MapPosition => mapPosition;
        public int PlatformCapacity => platformCapacity;
        public CargoDefinition[] GoodsForSale => goodsForSale;
    }
}
