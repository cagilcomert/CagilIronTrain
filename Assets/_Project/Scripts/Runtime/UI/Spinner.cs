using UnityEngine;

namespace IronCaravan.Runtime.UI
{
    /// <summary>Turns a gear. Uses unscaled time so gears keep turning while the game is paused.</summary>
    public sealed class Spinner : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = 12f;

        public float DegreesPerSecond { set => degreesPerSecond = value; }

        private void Update() => transform.Rotate(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime);
    }
}
