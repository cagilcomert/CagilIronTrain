using IronCaravan.Collections;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Stack-based pool: no Instantiate/Destroy churn. Get/Release O(1).</summary>
    public sealed class ObjectPool : MonoBehaviour
    {
        [SerializeField] private GameObject prefab;
        [SerializeField, Min(0)] private int prewarm = 8;

        private ArrayStack<GameObject> _free;

        private void Awake()
        {
            _free = new ArrayStack<GameObject>(Mathf.Max(1, prewarm));
            if (prefab != null) Prewarm();
        }

        /// <summary>Adds a pool to <paramref name="host"/> that copies <paramref name="template"/>. For pools made in code.</summary>
        public static ObjectPool Create(GameObject host, GameObject template, int prewarm)
        {
            var pool = host.AddComponent<ObjectPool>();
            pool.prefab = template;
            pool.prewarm = prewarm;
            pool.Prewarm();
            return pool;
        }

        private void Prewarm()
        {
            for (int i = 0; i < prewarm; i++) Release(CreateInstance());
        }

        public GameObject Get()
        {
            var go = _free.TryPop(out var pooled) ? pooled : CreateInstance();
            go.SetActive(true);
            return go;
        }

        public void Release(GameObject go)
        {
            go.SetActive(false);
            _free.Push(go);
        }

        private GameObject CreateInstance() => Instantiate(prefab, transform);
    }
}
