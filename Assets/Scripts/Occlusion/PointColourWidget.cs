using Streaming;
using UnityEngine;

namespace Occlusion
{
    public class PointColourWidget : MonoBehaviour
    {
        [SerializeField] private MeshRenderer ball1;
        [SerializeField] private MeshRenderer ball2;
        [SerializeField] private MeshRenderer arrow;

        [HideInInspector] public Vector3 normal = Vector3.forward;
        private float roll;

        private static void SetColour(MeshRenderer mat, Vector3 colour)
        {
            colour = new Vector3(colour.x / (1 + colour.x), colour.y / (1 + colour.y), colour.z / (1 + colour.z));
            Color col = (Vector4)colour;
            col.a = 1;
            mat.sharedMaterial.color = col.gamma;
        }

        public void SetBall1Colour(Vector3 colour) => SetColour(ball1, colour);
        public void SetBall2Colour(Vector3 colour) => SetColour(ball2, colour);
        public void SetArrowColour(Vector3 colour) => SetColour(arrow, colour);

        public void Update()
        {
            roll += 180 * Time.deltaTime;
            transform.rotation = Quaternion.LookRotation(normal, new Vector3(normal.y, -normal.x, 0).normalized) * Quaternion.Euler(0, 0, roll);
        }
    }
}