using System;
using IronCaravan.Collections;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>
    /// Telegraph messages arrive one by one. C# event instead of SendMessage;
    /// listeners subscribe in OnEnable and unsubscribe in OnDisable.
    /// </summary>
    public sealed class TelegraphFeed : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float secondsBetweenMessages = 2f;

        private readonly RingQueue<string> _pending = new RingQueue<string>(16);
        private float _timer;

        public event Action<string> MessageArrived;

        public int PendingCount => _pending.Count;

        public void Post(string message) => _pending.Enqueue(message);

        private void Update()
        {
            if (_pending.Count == 0) return;
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;

            _timer = secondsBetweenMessages;
            MessageArrived?.Invoke(_pending.Dequeue());
        }
    }
}
