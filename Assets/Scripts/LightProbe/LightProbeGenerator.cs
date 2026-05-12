using System;
using System.Collections.Generic;
using Compute;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Rendering;

namespace LightProbe
{
    public class LightProbeGenerator : IDisposable
    {
        private struct TriangleData
        {
            public Vector2 v1;
            public Vector2 v2;
            public Vector2 v3;
            public int index;
        }

        private static readonly int sizeof_TriangleData = System.Runtime.InteropServices.Marshal.SizeOf<TriangleData>();

        private static readonly int
            probeRadianceBid = Shader.PropertyToID("probeRadiance"),
            probeVectorAreaBid = Shader.PropertyToID("probeVectorArea"),
            sampleBid = Shader.PropertyToID("sample"),
            triangleDataBid = Shader.PropertyToID("triangleData"),
            rFloat3Bid = Shader.PropertyToID("rFloat3"),
            destBid = Shader.PropertyToID("dest");

        private static readonly int
            alphaPid = Shader.PropertyToID("alpha"),
            blackOffsetPid = Shader.PropertyToID("blackOffset"),
            imageWidthPid = Shader.PropertyToID("imageWidth"),
            imageHeightPid = Shader.PropertyToID("imageHeight"),
            probeVertexCountPid = Shader.PropertyToID("probeVertexCount"),
            probeAreaCorrectionPid = Shader.PropertyToID("probeAreaCorrection");

        private const string USE_PROBE_LIGHTING = "USE_PROBE_LIGHTING";

        private readonly int sumTriangleKid;

        private readonly ComputeShader lightProbeShader;

        private readonly ComputeBuffer
            probeVectorAreas,
            probeRadiance,
            triangleData,
            indirectArgs;

        private ComputeBuffer gainRef;

        private readonly TriangleData[] triangleDataHost;
        private readonly int[] indirectArgsHost;

        private readonly Vector3[] verts;
        private readonly int[] idxs;

        private readonly Vector3[] vectorAreas;
        private readonly int numFaces;

        private Vector3 blackOffset;

        public void Dispose()
        {
            probeVectorAreas?.Dispose();
            probeRadiance?.Dispose();
        }

        public LightProbeGenerator(ComputeShaders computeShaders, Vector3[] verts, int[] idxs)
        {
            lightProbeShader = computeShaders.LightProbe;

            numFaces = idxs.Length / 3;
            this.verts = verts;
            this.idxs = idxs;

            sumTriangleKid = lightProbeShader.FindKernel("SumTriangles");

            vectorAreas = new Vector3[numFaces];

            for (int i = 0; i < numFaces; ++i)
            {
                int i3 = i * 3;
                Vector3 v1 = verts[idxs[i3 + 0]];
                Vector3 v2 = verts[idxs[i3 + 1]];
                Vector3 v3 = verts[idxs[i3 + 2]];
                vectorAreas[i] = 0.5f * Vector3.Cross(v2 - v1, v3 - v1);
            }

            probeVectorAreas = new ComputeBuffer(numFaces, sizeof(float) * 3);
            probeVectorAreas.SetData(vectorAreas);

            probeRadiance = new ComputeBuffer(numFaces, sizeof(float) * 3);
            probeRadiance.SetData(new Vector3[numFaces]);

            triangleData = new ComputeBuffer(numFaces, sizeof_TriangleData);
            triangleDataHost = new TriangleData[numFaces];
            triangleData.SetData(triangleDataHost);

            indirectArgs = new ComputeBuffer(3, sizeof(uint), ComputeBufferType.IndirectArguments);
            indirectArgsHost = new int[indirectArgs.count];
            Array.Fill(indirectArgsHost, 1);

            SetConstants();
        }

        private void SetConstants()
        {
            lightProbeShader.SetBuffer(sumTriangleKid, triangleDataBid, triangleData);
            lightProbeShader.SetBuffer(sumTriangleKid, destBid, probeRadiance);
        }

        public void SetSampleParams(int width, int height, float alpha = 1)
        {
            lightProbeShader.SetInt(imageWidthPid, width);
            lightProbeShader.SetInt(imageHeightPid, height);
            lightProbeShader.SetFloat(alphaPid, alpha);
        }

        public void SetToneMappingParams(Vector3 black, ComputeBuffer gain)
        {
            blackOffset = black;
            gainRef = gain;

            lightProbeShader.SetVector(blackOffsetPid, blackOffset);
            lightProbeShader.SetBuffer(sumTriangleKid, rFloat3Bid, gainRef);
        }

        public void AddCommands(ComputePipeline cmd, ComputeBuffer sample)
        {
            cmd.UsingKernel(lightProbeShader, sumTriangleKid);
            cmd.SetBuffer(sampleBid, sample);
            cmd.DispatchIndirect(indirectArgs, 0);
        }

        public void UpdateProbeData(PassthroughCameraEye eye = PassthroughCameraEye.Left)
        {
            int c = 0;
            for (int i = 0; i < numFaces; ++i)
            {
                if (LightProbeHostUtil.TriangleOnScreen(verts, idxs, i * 3, out Vector2 v1, out Vector2 v2, out Vector2 v3, eye))
                    triangleDataHost[c++] = new TriangleData { index = i, v1 = v1, v2 = v2, v3 = v3 };
            }

            indirectArgsHost[0] = c;

            triangleData.SetData(triangleDataHost);
            indirectArgs.SetData(indirectArgsHost);
        }

        public void SetResults(Material[] materials, bool useLighting = true)
        {
            float surfaceArea = 0;
            foreach (Vector3 area in vectorAreas)
                surfaceArea += area.magnitude;

            float probeAreaCorrection = 4 * Mathf.PI / surfaceArea;

            foreach (Material mat in materials)
            {
                mat.SetBuffer(probeVectorAreaBid, probeVectorAreas);
                mat.SetBuffer(probeRadianceBid, probeRadiance);
                mat.SetInt(probeVertexCountPid, numFaces);
                mat.SetFloat(probeAreaCorrectionPid, probeAreaCorrection);

                mat.SetVector(blackOffsetPid, blackOffset);
                mat.SetBuffer(rFloat3Bid, gainRef);

                LocalKeyword keyword = mat.shader.keywordSpace.FindKeyword(USE_PROBE_LIGHTING);
                if (keyword.isValid)
                    mat.SetKeyword(keyword, useLighting);
            }
        }
    }
}