using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>A town: its name and what it trades. Shared, designer-editable; never written at runtime.</summary>
    [CreateAssetMenu(menuName = "Iron Caravan/Station")]
    public sealed class StationDefinition : ScriptableObject
    {
        [SerializeField] private int stationId;
        [SerializeField] private string displayName;
        [SerializeField, Min(1)] private int platformCapacity = 8;
        [Tooltip("Sold cheap here.")]
        [SerializeField] private CargoDefinition[] produces;
        [Tooltip("Bought at a good price here.")]
        [SerializeField] private CargoDefinition[] demands;

        public int StationId => stationId;
        public string DisplayName => displayName;
        public int PlatformCapacity => platformCapacity;
        public CargoDefinition[] Produces => produces;
        public CargoDefinition[] Demands => demands;
    }
}
