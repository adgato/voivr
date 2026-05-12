using System.IO;
using Compute;
using Interaction;
using PassthroughCameraSamples;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Experimental.Rendering;

namespace Test
{
    public class NoiseModelTest : MonoBehaviour
    {
        [SerializeField] private Texture2D debugTexture;
        [SerializeField] private Texture2D smoothTexture;
        [SerializeField] private ComputeShaders shaders;
        [SerializeField] private GrabbableSlider interval;
        [SerializeField] private Renderer targetRenderer;
        [SerializeField] private Material previewNoise;
        [SerializeField] private WebCamTextureManager webCamTextureManager;
        [SerializeField] private BlurSharpenPass testPass;

        private bool created;
        private bool frameUpdated;
        private RenderTexture rt;
        private ComputeBuffer image;
        private ComputePipeline cmd;
        private NoiseModel noiseModel;
        private float timer;

        private void Update()
        {
            timer += Time.deltaTime;

            if (timer > interval.value && frameUpdated)
            {
                timer = 0;
                frameUpdated = false;

                cmd.Invoke();
                noiseModel.Update();
            }

            if (webCamTextureManager.WebCamTexture && webCamTextureManager.WebCamTexture.didUpdateThisFrame)
            {
                frameUpdated = true;
                if (!created)
                {
                    CreateNoiseModel(webCamTextureManager.WebCamTexture);
                    created = true;
                }
            }
        }

        private void CreateNoiseModel(Texture source)
        {
            rt = new RenderTexture(source.width, source.height, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point
            };
            rt.Create();
            
            RenderTexture candVis = new RenderTexture(source.width / 32, source.height / 32, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point
            };
            candVis.Create();

            image = new ComputeBuffer(rt.width * rt.height, sizeof(float) * 3);

            noiseModel = new NoiseModel(shaders, rt.width, rt.height);

            cmd = new ComputePipeline(shaders, "Initial Copy");
            cmd.Blit(source, rt);
            cmd.Copy(rt, image);
            noiseModel.AddCommands(image, previewTarget: candVis);
            targetRenderer.sharedMaterial.mainTexture = candVis;
        }

        private void OnDestroy()
        {
            cmd?.Dispose();
            noiseModel?.Dispose();
            image?.Dispose();
            if (rt) rt.Release();
        }

        public void NoiseTime()
        {

        }

        public void CopyImage()
        {
            OnDestroy();

            Shader.SetGlobalVector("_AdjustHSV", new Vector4(0, 1, 1, 0));
            CreateNoiseModel(debugTexture);

            cmd.Invoke();
            noiseModel.Update();

            RenderTexture addedNoise = new RenderTexture(debugTexture.width, debugTexture.height, 0, GraphicsFormat.B10G11R11_UFloatPack32);
            RenderTexture blurred = new RenderTexture(debugTexture.width, debugTexture.height, 0, GraphicsFormat.B10G11R11_UFloatPack32);
            Texture2D copy = new Texture2D(blurred.width, blurred.height, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None);

            Graphics.Blit(smoothTexture, addedNoise, previewNoise);

            Timings timings = new Timings(10000);
            timings.Time(() => { testPass.OnRenderImage(addedNoise, blurred); return blurred; }, "slownoise");
            timings.Time(() => { testPass.OnRenderImageFast(addedNoise, blurred); return blurred; }, "fastnoise");
            Debug.Log(timings.Results("blur time"));

            targetRenderer.sharedMaterial.mainTexture = blurred;

            RenderTexture.active = blurred;
            copy.ReadPixels(new Rect(0, 0, blurred.width, blurred.height), 0, 0);
            copy.Apply();
            RenderTexture.active = null;

            Color[] pixels = copy.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = pixels[i].gamma;
                pixels[i].a = 1;
            }
            copy.SetPixels(pixels);
            copy.Apply();

            File.WriteAllBytes("Assets/synthetic_noise.png", copy.EncodeToPNG());
        }
    }
}