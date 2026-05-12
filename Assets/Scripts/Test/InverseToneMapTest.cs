using System;
using Compute;
using LightProbe;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Test
{
    public class InverseToneMapTest : MonoBehaviour
    {
        [SerializeField] private ComputeShaders shaders;
        [SerializeField] private Texture2D webCamImage;
        [SerializeField] private Texture2D depthImage;
        [SerializeField] private Material previewLinear;
        [SerializeField] [Range(0, 1)] private float depthFocalLength;
        [SerializeField] [Range(0, 1)] private float depthCentreX;
        [SerializeField] [Range(0, 1)] private float depthCentreY;
        [SerializeField] private Transform simulateEye;
        [SerializeField] private Transform pointLight;
        [SerializeField] private int numLayers;

        private ComputeBuffer gainBuffer;
        private RenderTexture rt;

        private void OnDestroy()
        {
            rt?.Release();
            gainBuffer?.Dispose();
        }

        public void CopyImage()
        {
            CameraUtil.defaultPose = new Pose(simulateEye.position, simulateEye.rotation);

            gainBuffer?.Dispose();
            gainBuffer = new ComputeBuffer(1, sizeof(float) * 3);
            gainBuffer.SetData(new[] { 0.001f * Vector3.one });

            previewLinear.SetBuffer("rFloat3", gainBuffer);
            previewLinear.SetVector("blackOffset", Vector3.zero);

            rt = new RenderTexture(webCamImage.width, webCamImage.height, 0, GraphicsFormat.B10G11R11_UFloatPack32)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point
            };
            rt.Create();
            previewLinear.mainTexture = rt;

            InverseToneMap inverseToneMap = new InverseToneMap(shaders, numLayers, webCamImage.width, webCamImage.height, depthImage.width);
            inverseToneMap.SetCameraParams(Vector3.zero);
            inverseToneMap.SetDepthParams(depthFocalLength * Vector2.one, new Vector2(depthCentreX, depthCentreY));
            inverseToneMap.BindGainBuffer(gainBuffer);
            inverseToneMap.UpdatePointLights(new[] { pointLight });
            inverseToneMap.UpdateEyePose();

            ComputePipeline cmd = new ComputePipeline(shaders);

            inverseToneMap.AddCommands(cmd, webCamImage, depthImage);
            cmd.Copy(inverseToneMap.GetLinearImage(), rt);
            cmd.Invoke();

            cmd.Dispose();
            inverseToneMap.Dispose();
        }
    }
}