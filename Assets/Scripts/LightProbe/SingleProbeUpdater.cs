using Compute;
using Interaction;
using PassthroughCameraSamples;
using Streaming;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LightProbe
{
    public class SingleProbeUpdater : MonoBehaviour
    {
        [SerializeField] private ComputeShaders shaders;
        [SerializeField] private Mesh icosphere;
        [SerializeField] private WebCamTextureManager webCamTextureManager;
        [SerializeField] private Material[] targetMaterials;
        [SerializeField] private MeshRenderer projectionRenderer;
        [SerializeField] private Texture2D testImage;

        [SerializeField] private GrabbableSlider alphaSlider;
        [SerializeField] private GrabbableSlider useLightingSlider;
        [SerializeField] private GrabbableSlider interval;

        private Vector3[] verts;
        private int[] idxs;

        private bool created;
        private bool frameUpdated;
        private RenderTexture target;
        private RenderTexture rt;
        private ComputeBuffer image;
        private ComputePipeline cmd;
        private LightProbeGenerator probeGenerator;
        private float timer;

        [SerializeField] private Vector3 gain = new(0.001f, 0.001f, 0.001f);
        [SerializeField] private Vector3 blackOffset = Vector3.zero;

        private ComputeBuffer gainBuffer;

        private void OnDestroy()
        {
            cmd?.Dispose();
            gainBuffer?.Dispose();
            probeGenerator?.Dispose();
            image?.Dispose();
            rt?.Release();
        }

        private void CreateProbeGenerator(Texture source)
        {
            LightProbeHostUtil.DeDuplicateVertices(icosphere, out verts, out idxs);

            for (int i = 0; i < verts.Length; ++i)
                verts[i].Normalize();

            rt = new RenderTexture(source.width, source.height, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point
            };
            rt.Create();

            image = new ComputeBuffer(rt.width * rt.height, sizeof(float) * 3);
            gainBuffer = new ComputeBuffer(1, sizeof(float) * 3);
            gainBuffer.SetData(new[] { gain });

            cmd = new ComputePipeline(shaders);

            float alpha = alphaSlider.value;
            bool useLighting = useLightingSlider.value > 0.5f;

            probeGenerator = new LightProbeGenerator(shaders, verts, idxs);
            probeGenerator.SetSampleParams(rt.width, rt.height, alpha);
            probeGenerator.SetToneMappingParams(blackOffset, gainBuffer);
            probeGenerator.SetResults(targetMaterials, useLighting);

            if (projectionRenderer)
            {
                projectionRenderer.transform.localScale = new Vector3(rt.width / 1000f, rt.height / 1000f, 1);
                projectionRenderer.sharedMaterial.mainTexture = rt;
            }

            cmd.Blit(source, rt);
            cmd.Copy(rt, image);
            probeGenerator.AddCommands(cmd, image);
        }

        private void Update()
        {
            timer += Time.deltaTime;

            if (alphaSlider.HasChanged() || useLightingSlider.HasChanged())
            {
                float alpha = alphaSlider.value;
                bool useLighting = useLightingSlider.value > 0.5f;

                probeGenerator?.SetSampleParams(rt.width, rt.height, alpha);
                probeGenerator?.SetResults(targetMaterials, useLighting);
            }

            if (timer > interval.value && frameUpdated)
            {
                timer = 0;
                frameUpdated = false;

                probeGenerator!.UpdateProbeData();
                cmd.Invoke();
            }

            if (webCamTextureManager.WebCamTexture && webCamTextureManager.WebCamTexture.didUpdateThisFrame)
            {
                frameUpdated = true;
                if (!created)
                {
                    CreateProbeGenerator(webCamTextureManager.WebCamTexture);
                    created = true;
                }
            }
        }

        public void CopyImage()
        {
            Texture2D source = testImage;

            CreateProbeGenerator(source);
            probeGenerator.UpdateProbeData();
            cmd.Invoke();

            cmd.Dispose();
            image.Dispose();
            cmd = null;
            image = null;
        }
    }
}