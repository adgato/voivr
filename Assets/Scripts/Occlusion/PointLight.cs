using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Occlusion
{
    [RequireComponent(typeof(Camera))]
    public class PointLight : MonoBehaviour
    {
        private static readonly int _PointShadowMapBid = Shader.PropertyToID("_PointShadowMap");
        private static readonly int _PointLightPosRangePid = Shader.PropertyToID("_PointLightPosRange");

        [SerializeField] private RenderTexture shadowCubemap;
        [SerializeField] private Shader depthShader;
        [SerializeField] private int facesPerFrame = 6;

        private int faceMask = 0;
        private Camera cam;

        public void Params()
        {
            Debug.Log($"light atten {Shader.GetGlobalVector("_LightAtten")}");
            Debug.Log($"light col {Shader.GetGlobalColor("_LightColor0")}");
            Debug.Log($"light pos {Shader.GetGlobalVector("_WorldSpaceLightPos0")}");
        }

        private void Awake()
        {
            shadowCubemap = new RenderTexture(256, 256, 0, GraphicsFormat.R8_UNorm)
            {
                dimension = UnityEngine.Rendering.TextureDimension.Cube
            };
            shadowCubemap.Create();

            cam = GetComponent<Camera>();
            cam.SetReplacementShader(depthShader, "RenderType");

            Vector4 posRange = transform.position;
            posRange.w = (cam.farClipPlane - 1) / cam.farClipPlane;

            Shader.SetGlobalTexture(_PointShadowMapBid, shadowCubemap);
            Shader.SetGlobalVector(_PointLightPosRangePid, posRange);

            for (int i = 0; i < facesPerFrame; ++i)
                faceMask += 1 << i;
        }

        private void OnEnable()
        {
            cam.backgroundColor = Color.white;
            cam.cullingMask = ~0;
        }

        private void OnDisable()
        {
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;
            cam.RenderToCubemap(shadowCubemap, ~0);
        }

        private void Update()
        {
            faceMask = ((faceMask << 1) | (faceMask >> 5)) & 0b111111;
            cam.RenderToCubemap(shadowCubemap, faceMask);

            if (transform.hasChanged)
            {
                transform.hasChanged = false;
                Vector4 posRange = transform.position;
                posRange.w = (cam.farClipPlane - 1) / cam.farClipPlane;
                Shader.SetGlobalVector(_PointLightPosRangePid, posRange);
            }
        }
    }
}