using UnityEngine;

namespace Interaction
{
    [RequireComponent(typeof(Collider))]
    public class GrabbableObject : MonoBehaviour, IInteractable
    {
        [SerializeField] private bool anchorTransform;
        [SerializeField] private bool rotateToFaceHeadset;
        private Matrix4x4 initialInvTransform;
        private bool hovering;
        private bool grabbing;
        private Transform headsetTransform;

        private void Update()
        {
            bool grabDown = OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger) || OVRInput.GetDown(OVRInput.Button.SecondaryHandTrigger);
            bool grab = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger) || OVRInput.Get(OVRInput.Button.SecondaryHandTrigger);

            if (hovering && grabDown)
            {
                grabbing = true;

                if (anchorTransform && TryGetComponent(out OVRSpatialAnchor anchor))
                    Destroy(anchor);

                initialInvTransform = Matrix4x4.TRS(
                    OVRInput.GetLocalControllerPosition(OVRInput.Controller.RTouch),
                    OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch),
                    Vector3.one
                ).inverse * transform.localToWorldMatrix;
            }
            hovering = false;

            if (grabbing && grab)
            {
                Matrix4x4 deltaTransform = Matrix4x4.TRS(
                    OVRInput.GetLocalControllerPosition(OVRInput.Controller.RTouch),
                    OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch),
                    Vector3.one
                ) * initialInvTransform;

                Quaternion deltaRotation = deltaTransform.rotation;
                if (rotateToFaceHeadset)
                {
                    if (!headsetTransform)
                        headsetTransform = Camera.main.transform;
                    deltaRotation = Quaternion.LookRotation(deltaTransform.GetPosition() - headsetTransform.position, Vector3.up);
                }
                transform.SetPositionAndRotation(deltaTransform.GetPosition(), deltaRotation);

            }
            else
            {
                if (grabbing && anchorTransform)
                    gameObject.AddComponent<OVRSpatialAnchor>();

                grabbing = false;
            }
        }

        public void OnHover()
        {
            hovering = true;
        }
    }
}
