using System;
using System.Collections.Generic;
using Compute;
using Depth;
using PassthroughCameraSamples;
using Streaming;
using UnityEngine;
using Random = UnityEngine.Random;

namespace PointCloud
{
    public class RoomBoundFinder : IDisposable
    {
        private static readonly int
            pointCapacityPid = Shader.PropertyToID("pointCapacity"),
            pointCountPid = Shader.PropertyToID("pointCount"),
            stepSizePid = Shader.PropertyToID("stepSize"),
            offsetPid = Shader.PropertyToID("offset");

        private static readonly int
            dataPointsBid = Shader.PropertyToID("dataPoints"),
            principleVectorsBid = Shader.PropertyToID("principleVectors"),
            updateBasisPointsBid = Shader.PropertyToID("updateBasisPoints"),
            updateBasisNormalsBid = Shader.PropertyToID("updateBasisNormals");

        private readonly int
            updateBasisPointsKid,
            colourPointsKid,
            getClustersKid,
            getBoundsKid;

        private readonly ComputeBuffer basisPoints;
        private readonly ComputeBuffer basisNormals;
        private readonly ComputeBuffer principleVectors;

        private readonly int stepSize;
        private readonly int batchSize;

        private readonly MaterialPropertyBlock block;

        private readonly ComputeShader pointCloudShader;
        private readonly ComputeShaders shaders;
        private ComputePipeline gatherCmd;

        private int gatheredCount;
        private readonly int pointCapcity;

        private const int
            Cluster1 = 0,
            Cluster2 = 1,
            PointMin = 2,
            PointMax = 3;

        private readonly Pose[] posesCovered;

        private Matrix4x4 worldToUnit;


        public void Dispose()
        {
            basisPoints?.Dispose();
            principleVectors?.Dispose();
            gatherCmd?.Dispose();
        }

        private static int ThreadGroups(int threads, int groupSize) => (threads + groupSize - 1) / groupSize;

        public RoomBoundFinder(ComputeShaders shaders, int stepSize, int capacity = 4096)
        {
            this.shaders = shaders;
            gatheredCount = 0;
            pointCapcity = capacity;
            this.stepSize = stepSize;

            Vector2Int depthRes = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Left).Resolution;
            batchSize = depthRes.x * depthRes.y / (stepSize * stepSize);

            pointCloudShader = shaders.RoomBoundFinder;
            basisPoints = new ComputeBuffer(capacity, sizeof(float) * 3);
            basisPoints.SetData(new Vector3[capacity]);

            basisNormals = new ComputeBuffer(capacity, sizeof(float) * 3);
            basisNormals.SetData(new Vector3[capacity]);

            updateBasisPointsKid = pointCloudShader.FindKernel("UpdateBasisPoints");
            colourPointsKid = pointCloudShader.FindKernel("ColourPoints");
            getClustersKid = pointCloudShader.FindKernel("GetClusters");
            getBoundsKid = pointCloudShader.FindKernel("GetBounds");

            principleVectors = new ComputeBuffer(4, sizeof(float) * 3);
            principleVectors.SetData(new[] { Vector3.right, Vector3.forward, Vector3.zero, Vector3.zero });

            posesCovered = new Pose[(capacity + batchSize - 1) / batchSize];

            block = new MaterialPropertyBlock();

            SetConstants();
        }

        private void SetConstants()
        {
            DepthNormalGenerator.SetDepthParams(pointCloudShader, updateBasisPointsKid);

            block.SetBuffer(updateBasisPointsBid, basisPoints);
            block.SetBuffer(updateBasisNormalsBid, basisNormals);

            pointCloudShader.SetInt(pointCapacityPid, pointCapcity);
            pointCloudShader.SetInt(stepSizePid, stepSize);
            pointCloudShader.SetInt(pointCountPid, 0);

            pointCloudShader.SetBuffer(colourPointsKid, updateBasisPointsBid, basisPoints);
            pointCloudShader.SetBuffer(colourPointsKid, updateBasisNormalsBid, basisNormals);

            pointCloudShader.SetBuffer(updateBasisPointsKid, updateBasisPointsBid, basisPoints);
            pointCloudShader.SetBuffer(updateBasisPointsKid, updateBasisNormalsBid, basisNormals);

            pointCloudShader.SetBuffer(getClustersKid, dataPointsBid, basisNormals);
            pointCloudShader.SetBuffer(getClustersKid, principleVectorsBid, principleVectors);

            pointCloudShader.SetBuffer(getBoundsKid, dataPointsBid, basisPoints);
            pointCloudShader.SetBuffer(getBoundsKid, principleVectorsBid, principleVectors);
        }

        public void SetGatheredPoints(Transform box)
        {
            Vector3[] points = new Vector3[pointCapcity];
            Vector3[] normals = new Vector3[pointCapcity];
            for (int i = 0; i < pointCapcity; ++i)
            {
                Vector3 point = new Vector3(Random.value, Random.value, Random.value);

                Vector3 normal;
                if (point.x > point.y && point.x > point.z)
                    normal = Vector3.right * Mathf.Sign(point.x);
                else if (point.y > point.z)
                    normal = Vector3.up * Mathf.Sign(point.y);
                else
                    normal = Vector3.forward * Mathf.Sign(point.z);

                points[i] = box.TransformPoint(point);
                normals[i] = box.TransformDirection(normal);
            }

            basisPoints.SetData(points);
            basisNormals.SetData(normals);
            pointCloudShader.SetInt(pointCountPid, pointCapcity);
        }

        public bool TryGather()
        {
            if (gatherCmd == null)
            {
                gatherCmd = new ComputePipeline(shaders);
                gatherCmd.DispatchDirect(pointCloudShader, updateBasisPointsKid, ThreadGroups(batchSize, 64));
            }

            int size = Mathf.Min(gatheredCount, posesCovered.Length);
            Pose pose = CameraUtil.GetDepthCameraPoseInWorld(PassthroughCameraEye.Left);
            for (int i = 0; i < size; ++i)
            {
                Pose compare = posesCovered[i];
                if ((pose.position - compare.position).sqrMagnitude < 1 && Quaternion.Angle(pose.rotation, compare.rotation) < 60)
                    return false;
            }

            gatherCmd.Invoke();

            posesCovered[gatheredCount % posesCovered.Length] = pose;

            gatheredCount++;
            pointCloudShader.SetInt(pointCountPid, gatheredCount * batchSize);

            return true;
        }

        public void UpdateRoomBounds(float padding = 0.05f, int iterations = 50, bool logConvergence = false)
        {
            Vector3[] data;
            if (logConvergence)
            {
                Vector3[] prev = new Vector3[principleVectors.count];
                data = new Vector3[principleVectors.count];
                for (int i = 0; i < iterations; i++)
                {
                    pointCloudShader.Dispatch(getClustersKid, 1, 1, 1);

                    data.CopyTo(prev, 0);
                    principleVectors.GetData(data);

                    if (i > 0)
                    {
                        float d1 = Vector3.Angle(prev[Cluster1], data[Cluster1]);
                        float d2 = Vector3.Angle(prev[Cluster2], data[Cluster2]);
                        DebugOut.Log($"[RoomBound] iter {i}: cluster delta = {d1:F3}°, {d2:F3}°");
                    }
                }
                pointCloudShader.Dispatch(getBoundsKid, 1, 1, 1);
                DebugOut.Commit(nameof(UpdateRoomBounds));
            }
            else
            {
                using ComputePipeline cmd = new ComputePipeline(shaders);
                for (int i = 0; i < iterations; ++i)
                    cmd.DispatchDirect(pointCloudShader, getClustersKid, 1);
                cmd.DispatchDirect(pointCloudShader, getBoundsKid, 1);
                cmd.Invoke();

                data = new Vector3[principleVectors.count];
            }

            principleVectors.GetData(data);

            Vector3 fwd = data[Cluster1];
            Vector3 rht = data[Cluster2];

            float theta1 = Mathf.Atan2(fwd.z, fwd.x);
            float theta2 = Mathf.Atan2(rht.z, rht.x);
            float theta = (theta1 + theta2) * 0.5f + Mathf.PI * 0.25f;

            fwd = new Vector3(Mathf.Cos(theta), 0, Mathf.Sin(theta));

            Quaternion rotation = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 min = data[PointMin] - Vector3.one * padding;
            Vector3 max = data[PointMax] + Vector3.one * padding;
            worldToUnit = Matrix4x4.Rotate(Quaternion.Inverse(rotation));
            worldToUnit = Matrix4x4.Translate(-min) * worldToUnit;
            Vector3 scale = new Vector3(
                1 / (max.x - min.x),
                1 / (max.y - min.y),
                1 / (max.z - min.z)
            );
            worldToUnit = Matrix4x4.Scale(scale) * worldToUnit;
        }

        public Matrix4x4 GetBounds() => worldToUnit;

        public void PreviewBounds(Transform unitCube)
        {
            if (!unitCube)
                return;
            Matrix4x4 unitToWorld = worldToUnit.inverse;
            unitCube.position = unitToWorld.GetPosition();
            unitCube.rotation = unitToWorld.rotation;
            unitCube.localScale = unitToWorld.lossyScale;
        }

        public void DrawColouredPointCloud(ComputeBuffer image, int offset, Material pointCloudMat)
        {
            int size = image.count / (stepSize * stepSize);

            pointCloudShader.SetInt(offsetPid, offset);
            pointCloudShader.SetBuffer(colourPointsKid, dataPointsBid, image);
            pointCloudShader.Dispatch(colourPointsKid, ThreadGroups(size, 64), 1, 1);

            RenderParams rparams = new RenderParams(pointCloudMat)
            {
                matProps = block,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100)
            };
            Graphics.RenderPrimitives(rparams, MeshTopology.Triangles, 3, size);
        }

        public void DrawPointCloud(Material pointCloudMat)
        {
            RenderParams rparams = new RenderParams(pointCloudMat)
            {
                matProps = block,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100)
            };
            int size = Mathf.Min(gatheredCount * batchSize, pointCapcity);
            Graphics.RenderPrimitives(rparams, MeshTopology.Triangles, 3, size);
        }
    }
}