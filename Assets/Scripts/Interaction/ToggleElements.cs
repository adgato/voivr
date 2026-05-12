using System;
using UnityEngine;

namespace Interaction
{
    public class ToggleElements : MonoBehaviour
    {
        [SerializeField] private OVRInput.Button button;
        [SerializeField] private GameObject[] objects;
        [SerializeField] private Behaviour[] behaviours;
        [SerializeField] private bool toggle;

        private void Start()
        {
            foreach (GameObject obj in objects)
                obj.SetActive(toggle);
            foreach (Behaviour obj in behaviours)
                obj.enabled = toggle;
        }

        private void Update()
        {
            if (OVRInput.GetDown(button))
            {
                toggle ^= true;
                foreach (GameObject obj in objects)
                    obj.SetActive(toggle);
                foreach (Behaviour obj in behaviours)
                    obj.enabled = toggle;
            }
        }
    }
}