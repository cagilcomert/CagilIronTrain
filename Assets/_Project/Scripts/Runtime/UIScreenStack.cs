using IronCaravan.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IronCaravan.Runtime
{
    /// <summary>Menu navigation: Back (Escape) always returns to the previous screen.</summary>
    public sealed class UIScreenStack : MonoBehaviour
    {
        [SerializeField] private GameObject rootScreen;
        [Tooltip("Off when another script (the game manager) decides what Escape does.")]
        [SerializeField] private bool handleEscape = true;

        private readonly ArrayStack<GameObject> _screens = new ArrayStack<GameObject>(8);

        public int Count => _screens.Count;
        public GameObject Current => _screens.TryPeek(out var top) ? top : null;

        public bool HandleEscape
        {
            get => handleEscape;
            set => handleEscape = value;
        }

        private void Start()
        {
            if (rootScreen != null && _screens.Count == 0) Push(rootScreen);
        }

        private void Update()
        {
            if (!handleEscape) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Back();
        }

        public void Push(GameObject screen)
        {
            if (_screens.TryPeek(out var current)) current.SetActive(false);
            screen.SetActive(true);
            _screens.Push(screen);
        }

        /// <summary>Pops the top screen. Returns false at the root, which always stays.</summary>
        public bool Back()
        {
            if (_screens.Count <= 1) return false;
            _screens.Pop().SetActive(false);
            _screens.Peek().SetActive(true);
            return true;
        }

        /// <summary>Hides everything and starts a new history at <paramref name="root"/>.</summary>
        public void ResetTo(GameObject root)
        {
            while (_screens.TryPop(out var screen)) screen.SetActive(false);
            Push(root);
        }
    }
}
