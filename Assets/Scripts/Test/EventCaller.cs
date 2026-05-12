using UnityEngine;
using UnityEngine.Events;

namespace Test
{
    public class EventCaller : MonoBehaviour
    {
        [SerializeField] private UnityEvent callEvent;
        [SerializeField] private bool callOnStart;

        private void Start()
        {
            if (callOnStart)
                Invoke();
        }

        public void Invoke() => callEvent.Invoke();
    }
}