using System;
using System.Collections.Generic;
using System.Linq;
using Compute;
using LightProbe;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Random = UnityEngine.Random;

namespace Test
{
    public class SingleProbeTest : MonoBehaviour
    {
        [SerializeField] private ComputeShaders shaders;
        [SerializeField] private Mesh icosphere;
        [SerializeField] private Material[] targetMaterials;
        [SerializeField] private MeshRenderer projectionRenderer;
        [SerializeField] private Texture2D testImage;
        [SerializeField] private Vector3 gain = new(0.001f, 0.001f, 0.001f);
        [SerializeField] private Vector3 blackOffset = Vector3.zero;


        private RenderTexture rt;
        private ComputeBuffer image;
        private ComputeBuffer gainBuffer;

        private LightProbeGenerator probeGenerator;

        private void OnDestroy()
        {
            probeGenerator?.Dispose();
            gainBuffer?.Dispose();
        }

        public void TestDrawTriangle()
        {
            LightProbeHostUtil.DeDuplicateVertices(icosphere, out Vector3[] verts, out int[] idxs);

            for (int i = 0; i < verts.Length; ++i)
                verts[i].Normalize();

            rt = new RenderTexture(testImage.width, testImage.height, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                enableRandomWrite = true,
                filterMode = FilterMode.Point
            };
            rt.Create();

            image = new ComputeBuffer(rt.width * rt.height, sizeof(float) * 3);
            gainBuffer = new ComputeBuffer(1, sizeof(float) * 3);
            gainBuffer.SetData(new[] { gain });


            using ComputePipeline cmd = new ComputePipeline(shaders);

            probeGenerator?.Dispose();
            probeGenerator = new LightProbeGenerator(shaders, verts, idxs);
            probeGenerator.SetSampleParams(rt.width, rt.height);
            probeGenerator.SetToneMappingParams(blackOffset, gainBuffer);
            probeGenerator.UpdateProbeData();
            probeGenerator.SetResults(targetMaterials);

            if (projectionRenderer)
            {
                projectionRenderer.transform.localScale = new Vector3(rt.width / 1000f, rt.height / 1000f, 1);
                projectionRenderer.sharedMaterial.mainTexture = rt;
            }
            

            cmd.Blit(testImage, rt);
            cmd.Copy(rt, image);
            probeGenerator.AddCommands(cmd, image);

            cmd.Invoke();

            image.Dispose();
        }
    }
}