using System;
using UnityEngine;

namespace Interaction
{
    [RequireComponent(typeof(Collider))]
    public class GrabbableSlider : MonoBehaviour, IInteractable
    {
        [SerializeField] private string displayName;
        [SerializeField] private Vector2 range;
        [SerializeField] private float defaultValue;
        [SerializeField] private bool readOnly;
        [SerializeField] private Transform ball;
        [SerializeField] private TextMesh displayValueText;
        [SerializeField] private TextMesh displayNameText;
        private bool hovering;
        private bool grabbing;
        private float t;
        private bool changed;

        public float value
        {
            get => defaultValue;
            set
            {
                changed = true;
                defaultValue = Mathf.Clamp(value, range.x, range.y);
                t = Mathf.InverseLerp(range.x, range.y, value);

                Vector3 extent = transform.localRotation * Vector3.up * transform.localScale.y;
                Vector3 start = transform.localPosition - extent;
                Vector3 lineDir = 2 * extent;
                ball.localPosition = start + t * lineDir;
                displayValueText.text = $"{defaultValue}";
            }
        }

        public bool HasChanged(bool reset = true)
        {
            bool has = changed;
            changed &= !reset;
            return has;
        }

        private void Update()
        {
            if (hovering && OVRInput.GetDown(OVRInput.Button.SecondaryIndexTrigger))
                grabbing = true;
            hovering = false;

            if (grabbing && OVRInput.Get(OVRInput.Button.SecondaryIndexTrigger))
            {
                Vector3 origin = OVRInput.GetLocalControllerPosition(OVRInput.Controller.RTouch);
                Vector3 direction = OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch) * Vector3.forward;

                Vector3 extent = transform.rotation * Vector3.up * transform.lossyScale.y;
                Vector3 start = transform.position - extent;

                Vector3 lineDir = 2 * extent;
                Vector3 w0 = start - origin;

                float a = Vector3.Dot(lineDir, lineDir);
                float b = Vector3.Dot(lineDir, direction);
                float c = Vector3.Dot(direction, direction);
                float d = Vector3.Dot(lineDir, w0);
                float e = Vector3.Dot(direction, w0);

                float denom = a * c - b * b;

                t = 0;
                if (denom > 0.0001f)
                    t = (b * e - c * d) / denom;

                value = Mathf.Lerp(range.x, range.y, t);
            }
            else
                grabbing = false;
        }

        public void OnHover()
        {
            hovering = !readOnly;
        }
    }
}