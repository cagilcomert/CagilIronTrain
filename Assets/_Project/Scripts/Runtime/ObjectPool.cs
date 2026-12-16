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
            for (int i = 0; i < prewarm; i++) Release(Create());
        }

        public GameObject Get()
        {
            var go = _free.TryPop(out var pooled) ? pooled : Create();
            go.SetActive(true);
            return go;
        }

        public void Release(GameObject go)
        {
            go.SetActive(false);
            _free.Push(go);
        }

        private GameObject Create() => Instantiate(prefab, transform);
    }
}
