using System;
using UnityEngine;

namespace Interaction
{
    public class ControllerRay : MonoBehaviour
    {
        [SerializeField] private Transform rayLine;
        [SerializeField] private Transform cursor;
        [SerializeField] private LayerMask layerMask;


        private void Update()
        {
            bool hovering = Physics.Raycast(transform.position, transform.forward, out RaycastHit hitInfo, 1000, layerMask);
            rayLine.gameObject.SetActive(hovering);
            cursor.gameObject.SetActive(hovering);
            if (hovering)
            {
                if (hitInfo.collider.TryGetComponent(out IInteractable interactable))
                    interactable.OnHover();

                rayLine.localScale = new Vector3(1, 1, hitInfo.distance);
                cursor.localPosition = new Vector3(0, 0, hitInfo.distance - 0.01f);
                cursor.rotation = Quaternion.LookRotation(hitInfo.normal);
            }
        }
    }
}