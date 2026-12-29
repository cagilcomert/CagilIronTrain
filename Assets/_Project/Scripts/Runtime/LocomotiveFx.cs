using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Smoke and engine chuffs that follow the throttle. Pure presentation, no game state.</summary>
    public sealed class LocomotiveFx : MonoBehaviour
    {
        [SerializeField] private LocomotiveController locomotive;
        [SerializeField] private Material smokeMaterial;
        [SerializeField] private Vector3 chimneyLocalPosition = new Vector3(0f, 1.8f, 0.85f);
        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;

        private ParticleSystem _smoke;
        private ParticleSystem.EmissionModule _emission;
        private AudioSource _audio;
        private float _chuffTimer;

        private void Awake()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0.6f;
            _audio.dopplerLevel = 0f;
            _smoke = CreateSmoke();
            _emission = _smoke.emission;
        }

        public void Whistle()
        {
            if (_audio != null) _audio.PlayOneShot(SoundKit.Whistle, volume);
        }

        private void Update()
        {
            if (locomotive == null) return;
            float speed = Mathf.Abs(locomotive.Speed);
            bool pulling = locomotive.Throttle > 0f;
            _emission.rateOverTime = 3f + speed * (pulling ? 4f : 1.5f);

            _chuffTimer -= Time.deltaTime;
            if (_chuffTimer > 0f || Time.timeScale <= 0f) return;
            _chuffTimer = speed > 0.3f ? Mathf.Clamp(2.4f / speed, 0.11f, 0.9f) : 1.4f;
            float loud = speed > 0.3f ? (pulling ? 1f : 0.6f) : 0.25f;
            _audio.pitch = 0.85f + Mathf.Min(speed, 14f) * 0.02f;
            _audio.PlayOneShot(SoundKit.Chuff, volume * loud);
        }

        /// <summary>A round, soft-edged puff; without a texture every particle is a flat square.</summary>
        private static Texture2D SoftPuff()
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * a * a * (3f - 2f * a)));
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "SmokePuff", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private ParticleSystem CreateSmoke()
        {
            var go = new GameObject("Smoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = chimneyLocalPosition;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.73f, 0.7f, 0.55f), new Color(0.5f, 0.48f, 0.46f, 0.55f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.04f;
            main.maxParticles = 300;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.12f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3.2f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (smokeMaterial != null)
            {
                var material = new Material(smokeMaterial);
                material.SetTexture("_BaseMap", SoftPuff());
                renderer.sharedMaterial = material;
            }

            ps.Play();
            return ps;
        }
    }
}
