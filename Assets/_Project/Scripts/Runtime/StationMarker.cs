using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>A station on the line: its trade profile and the platform visuals (waiting figures, signal lamp).</summary>
    public sealed class StationMarker : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private string displayName = "Station";
        [SerializeField] private CargoDefinition[] produces;
        [SerializeField] private CargoDefinition[] demands;
        [SerializeField] private GameObject[] waitingFigures;
        [SerializeField] private Renderer signalLamp;

        private MaterialPropertyBlock _block;
        private int _shownWaiting = -1;
        private int _lampState = -1;

        public string DisplayName => displayName;
        public CargoDefinition[] Produces => produces;
        public CargoDefinition[] Demands => demands;

        /// <summary>Where the platform sits along the track, set by the game manager at start.</summary>
        public float TrackDistance { get; set; }

        public void ShowWaiting(int count)
        {
            if (waitingFigures == null || count == _shownWaiting) return;
            _shownWaiting = count;
            for (int i = 0; i < waitingFigures.Length; i++)
                if (waitingFigures[i] != null) waitingFigures[i].SetActive(i < count);
        }

        /// <summary>0 = idle (amber), 1 = next stop (green), 2 = price boom (magenta).</summary>
        public void SetLamp(int state)
        {
            if (signalLamp == null || state == _lampState) return;
            _lampState = state;
            _block ??= new MaterialPropertyBlock();
            Color c = state == 2 ? new Color(1f, 0.3f, 0.85f) : state == 1 ? new Color(0.35f, 1f, 0.45f) : new Color(1f, 0.65f, 0.2f);
            signalLamp.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            _block.SetColor(EmissionId, c * 3f);
            signalLamp.SetPropertyBlock(_block);
        }
    }
}
