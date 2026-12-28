using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>A station on the line: its trade profile and the platform visuals (signal lamp, boarding camera spot).</summary>
    public sealed class StationMarker : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [Tooltip("Town data. The fields below are only used when this is empty.")]
        [SerializeField] private StationDefinition definition;
        [SerializeField] private string displayName = "Station";
        [SerializeField] private CargoDefinition[] produces;
        [SerializeField] private CargoDefinition[] demands;
        [SerializeField] private GameObject[] waitingFigures;
        [SerializeField] private Renderer signalLamp;

        private MaterialPropertyBlock _block;
        private int _lampState = -1;
        private PlatformView _platform;

        public string DisplayName => definition != null ? definition.DisplayName : displayName;
        public CargoDefinition[] Produces => definition != null ? definition.Produces : produces;
        public CargoDefinition[] Demands => definition != null ? definition.Demands : demands;
        public int PlatformCapacity => definition != null ? definition.PlatformCapacity : 8;

        /// <summary>Where the platform sits on the loop with every switch straight; set once by the game manager.</summary>
        public float MainDistance { get; set; }

        /// <summary>Where it sits along the current route.</summary>
        public float TrackDistance { get; set; }

        /// <summary>False while a switch sends trains past this town.</summary>
        public bool Reachable { get; set; } = true;

        private static Material _signMaterial;

        /// <summary>The built-in text material shows through everything, both faces of the board at once; swap it.</summary>
        private void Start()
        {
            foreach (var sign in GetComponentsInChildren<TextMesh>())
            {
                if (_signMaterial == null)
                {
                    var shader = Resources.Load<Shader>("UI/SignText");
                    if (shader == null || sign.font == null) return;
                    _signMaterial = new Material(shader) { mainTexture = sign.font.material.mainTexture };
                }
                sign.GetComponent<MeshRenderer>().sharedMaterial = _signMaterial;
            }
        }

        /// <summary>The visible line on this platform. Built on first use from the figures placed in the scene.</summary>
        public PlatformView Platform
        {
            get
            {
                if (_platform == null)
                {
                    _platform = gameObject.AddComponent<PlatformView>();
                    _platform.Build(waitingFigures);
                }
                return _platform;
            }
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
