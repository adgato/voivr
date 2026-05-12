using System;
using Compute;
using Depth;
using PassthroughCameraSamples;
using PointCloud;
using Streaming;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Occlusion
{
    public class ColourTracker : IDisposable
    {
        private struct SampleData
        {
            public Vector3 colour;
            public Vector3 normal;
            public Vector3 position;
        }

        private static readonly int sizeof_ShadowData = System.Runtime.InteropServices.Marshal.SizeOf<SampleData>();

        private static readonly int
            capacityPid = Shader.PropertyToID("capacity"),
            positionPid = Shader.PropertyToID("position"),
            normalPid = Shader.PropertyToID("normal"),
            lightPosPid = Shader.PropertyToID("lightPos"),
            targetBallPid = Shader.PropertyToID("targetBall"),
            justSaturatedPid = Shader.PropertyToID("justSaturated"),
            _PointLightColourPid = Shader.PropertyToID("_PointLightColour");

        private static readonly int
            imageBid = Shader.PropertyToID("image"),
            sampleDataBid = Shader.PropertyToID("sampleData");

        private readonly int
            pushSamplesKid,
            ambientLightKid;

        private readonly ComputeBuffer sampleDataBuffer;
        private readonly ComputePipeline cmd;

        private readonly ComputeShader colourTracker;
        private readonly int capacity;

        private readonly float lr;

        private GMMFitter observedColour;
        private Vector3 albedo;
        private Vector3 lightPos;
        private Vector3 lightColour;
        private int numSamples;
        private readonly int imageSize;
        private readonly int recentWindow;

        private Vector3 colourTrackerPos;

        private PointCloudGen pointCloudGen;

        private readonly PointColourWidget widget;

        private bool shadowMode;

        private SampleData[] sampleData;

        private static int ThreadGroups(int threads, int groupSize = 64) => (threads + groupSize - 1) / groupSize;

        public void Dispose()
        {
            cmd?.Dispose();
            sampleDataBuffer?.Dispose();
        }

        public ColourTracker(ComputeShaders shaders, PointColourWidget widget, int capacity, float learningRate = 0.01f)
        {
            cmd = new ComputePipeline(shaders);
            this.widget = widget;
            colourTracker = shaders.ColourTracker;

            this.capacity = capacity;
            lr = learningRate;

            recentWindow = capacity * 50;

            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Left);
            imageSize = intrinsics.Resolution.x * intrinsics.Resolution.y;

            sampleDataBuffer = new ComputeBuffer(capacity, sizeof_ShadowData, ComputeBufferType.Counter);
            sampleDataBuffer.SetData(new SampleData[capacity]);
            sampleDataBuffer.SetCounterValue(0);

            observedColour = new GMMFitter(learningRate);
            pushSamplesKid = colourTracker.FindKernel("PushSamples");
            ambientLightKid = colourTracker.FindKernel("AmbientLight");

            SetConstants();
        }

        private void SetConstants()
        {
            DepthNormalGenerator.SetDepthParams(colourTracker, pushSamplesKid);
            colourTracker.SetInt(capacityPid, capacity);
            colourTracker.SetBuffer(pushSamplesKid, sampleDataBid, sampleDataBuffer);
            colourTracker.SetBuffer(ambientLightKid, sampleDataBid, sampleDataBuffer);
            Shader.SetGlobalVector(_PointLightColourPid, Vector4.zero);
        }

        public void SetVoxels(PointCloudGen pointCloudGen)
        {
            pointCloudGen.SetVoxelData(colourTracker, ambientLightKid);
        }

        public void ResetTracking()
        {
            numSamples = 0;
            observedColour = new GMMFitter(lr);
            colourTracker.SetVector(positionPid, Vector4.zero);
            colourTracker.SetVector(normalPid, Vector4.zero);
        }

        public void SetShadowMode()
        {
            shadowMode = true;
            ResetTracking();
        }

        public void SetAlbedoMode(float albedo01)
        {
            albedo = Vector3.one * albedo01;
            shadowMode = false;
            ResetTracking();
        }

        public void RestoreState(Vector4 value, bool saturated)
        {
            lightColour = value;
            if (saturated)
                pointCloudGen.UpdateSaturatedColour(value);
            else
                Shader.SetGlobalVector(_PointLightColourPid, value);
        }

        public Vector4 GetState() => lightColour;

        public void UpdateTarget(Vector3 targetPos, float radius)
        {
            if (targetPos == colourTrackerPos)
                return;
            colourTrackerPos = targetPos;
            colourTracker.SetVector(targetBallPid, new Vector4(targetPos.x, targetPos.y, targetPos.z, radius));
            // if (shadowMode)
            ResetTracking();
        }

        public void UpdateLightPos(Vector3 lightPos)
        {
            this.lightPos = lightPos;
            colourTracker.SetVector(lightPosPid, lightPos);
        }

        public void AddPointLightCommands(ComputeBuffer image)
        {
            colourTracker.SetBuffer(pushSamplesKid, imageBid, image);

            cmd.DispatchDirect(colourTracker, pushSamplesKid, ThreadGroups(imageSize));
            cmd.DispatchDirect(colourTracker, ambientLightKid, 1);
            cmd.AsyncReadback<SampleData>(sampleDataBuffer, PointLightOnReadback);
        }

        public void UpdateWithPointLight()
        {
            cmd.Invoke();
        }

        public void UpdateWithSaturatedMips(PointCloudGen pointCloudGen)
        {
            this.pointCloudGen = pointCloudGen;
            colourTracker.Dispatch(pushSamplesKid, ThreadGroups(imageSize), 1, 1);
            pointCloudGen.UpdateMips(justSaturated: true);
            colourTracker.SetInt(justSaturatedPid, 1);
            colourTracker.Dispatch(ambientLightKid, 1, 1, 1);
            pointCloudGen.UpdateMips(justSaturated: false);
            colourTracker.SetInt(justSaturatedPid, 0);
            colourTracker.Dispatch(ambientLightKid, 1, 1, 1);

            sampleData ??= new SampleData[sampleDataBuffer.count];

#if UNITY_EDITOR

            sampleDataBuffer.GetData(sampleData);
            SaturatedOnReadback(sampleData);
#else
            AsyncGPUReadback.Request(sampleDataBuffer, request =>
            {
                request.GetData<SampleData>().CopyTo(sampleData);
                if (!request.hasError)
                    SaturatedOnReadback(sampleData);
            });
#endif
        }

        private void PointLightOnReadback(SampleData[] data)
        {
            Vector3 ambient = data[0].colour;

            for (int i = 2; i < capacity; ++i)
            {
                int j = Random.Range(i, capacity);
                (data[j], data[i]) = (data[i], data[j]);
            }

            if (shadowMode)
                EstimateShadowMode(data, ambient);
            else
                EstimateAlbedoMode(data, ambient);
        }

        private void SaturatedOnReadback(SampleData[] data)
        {
            Vector3 sat = data[1].colour;
            Vector3 amb = data[0].colour;

            for (int i = 2; i < capacity; ++i)
            {
                int j = Random.Range(i, capacity);
                (data[j], data[i]) = (data[i], data[j]);
            }

            EstimateSaturatedMode(data, sat, amb);
        }

        private void EstimateShadowMode(SampleData[] data, Vector3 ambient)
        {
            Vector3 position = Vector3.zero;
            Vector3 normal = Vector3.zero;

            int count = 0;

            for (int i = 2; i < capacity; ++i)
            {
                SampleData sample = data[i];
                if (sample.normal.sqrMagnitude < 0.5)
                    continue;

                count++;
                position += sample.position;
                normal += sample.normal;
                observedColour.Update(sample.colour);
            }

            if (count == 0)
                return;

            position /= count;
            normal.Normalize();

            albedo = observedColour.LowMean();
            albedo.Scale(new Vector3(1 / ambient.x, 1 / ambient.y, 1 / ambient.z));

            Vector3 toLight = lightPos - position;
            float cosTheta = Vector3.Dot(toLight.normalized, normal);

            if (cosTheta > 0)
            {
                float geometric = cosTheta / toLight.sqrMagnitude;
                Vector3 incomingLight = observedColour.HighMean();
                incomingLight.Scale(new Vector3(1 / albedo.x, 1 / albedo.y, 1 / albedo.z));

                numSamples += count;
                lightColour = (incomingLight - ambient) / geometric;
            }

            colourTracker.SetVector(positionPid, position);
            colourTracker.SetVector(normalPid, normal);
            Shader.SetGlobalVector(_PointLightColourPid, lightColour);

            if (widget)
            {
                widget.transform.position = position;
                widget.normal = normal;
                widget.SetArrowColour(observedColour.Mean());
                widget.SetBall1Colour(observedColour.LowMean());
                widget.SetBall2Colour(observedColour.HighMean());
            }
        }

        private void EstimateAlbedoMode(SampleData[] data, Vector3 ambient)
        {
            int count = 0;
            Vector3 lightColour1 = Vector3.zero;

            Vector3 colour = Vector3.zero;
            Vector3 position = Vector3.zero;
            Vector3 normal = Vector3.zero;

            for (int i = 2; i < capacity; ++i)
            {
                SampleData sample = data[i];
                if (sample.normal.sqrMagnitude < 0.5)
                    continue;

                sample.normal.Normalize();
                Vector3 toLight = lightPos - sample.position;
                float cosTheta = Vector3.Dot(toLight.normalized, sample.normal);

                if (cosTheta > 0)
                {
                    float geometric = cosTheta / toLight.sqrMagnitude;
                    Vector3 incomingLight = sample.colour;
                    incomingLight.Scale(new Vector3(1 / albedo.x, 1 / albedo.y, 1 / albedo.z));

                    count++;
                    position += sample.position;
                    normal += sample.normal;
                    colour += sample.colour;
                    lightColour1 += Vector3.Max(Vector3.zero, incomingLight - ambient) / geometric;
                }
            }

            if (count == 0)
                return;

            numSamples += count;
            lightColour += (lightColour1 - lightColour * count) / numSamples;
            if (numSamples > 2 * recentWindow)
                numSamples = recentWindow;

            colourTracker.SetVector(positionPid, position / count);
            colourTracker.SetVector(normalPid, normal.normalized);
            Shader.SetGlobalVector(_PointLightColourPid, lightColour);

            if (widget)
            {
                Vector3 toLight = lightPos - position / count;
                Vector3 resconstructColour = albedo;
                resconstructColour.Scale(ambient + lightColour * Mathf.Max(0, Vector3.Dot(toLight.normalized, normal.normalized)) / toLight.sqrMagnitude);
                Vector3 resconstructColour2 = albedo;
                resconstructColour2.Scale(ambient);

                widget.transform.position = position / count;
                widget.normal = normal.normalized;
                widget.SetArrowColour(colour / count);
                widget.SetBall1Colour(resconstructColour2);
                widget.SetBall2Colour(resconstructColour);
            }
        }


        private void EstimateSaturatedMode(SampleData[] data, Vector3 satCount, Vector3 ambLight)
        {
            int count = 0;

            Vector3 colour = Vector3.zero;
            Vector3 position = Vector3.zero;
            Vector3 normal = Vector3.zero;

            // the old lightColour is multipled by the count in compute shader to get satLight, so divide by it here to retrieve new satCount
            lightColour = pointCloudGen.GetSaturatedColour();
            Vector3 unsatLight = ambLight - Vector3.Scale(satCount, lightColour);
            Vector3 satCountRcp = new Vector3(
                satCount.x < 1e-6f ? 0 : 1 / satCount.x,
                satCount.y < 1e-6f ? 0 : 1 / satCount.y,
                satCount.z < 1e-6f ? 0 : 1 / satCount.z
            );

            for (int i = 2; i < capacity; ++i)
            {
                SampleData sample = data[i];
                if (sample.normal.sqrMagnitude < 0.5)
                    continue;

                count++;
                position += sample.position;
                normal += sample.normal;
                colour += sample.colour;
            }

            if (count == 0)
                return;

            Vector3 incomingLight = colour / count;
            incomingLight.Scale(new Vector3(1 / albedo.x, 1 / albedo.y, 1 / albedo.z));
            Vector3 lightColour1 = incomingLight - unsatLight;
            lightColour1.Scale(satCountRcp);

            numSamples += count;
            lightColour += (lightColour1 - lightColour) * ((float)count / numSamples);
            if (numSamples > 2 * recentWindow)
                numSamples = recentWindow;

            colourTracker.SetVector(positionPid, position / count);
            colourTracker.SetVector(normalPid, normal.normalized);
            pointCloudGen.UpdateSaturatedColour(lightColour);

            if (widget)
            {
                Vector3 resconstructColour = albedo;
                resconstructColour.Scale(unsatLight + Vector3.Scale(satCount, lightColour));
                Vector3 resconstructColour2 = albedo;
                resconstructColour2.Scale(unsatLight);

                widget.transform.position = position / count;
                widget.normal = normal.normalized;
                widget.SetArrowColour(colour / count);
                widget.SetBall1Colour(resconstructColour2);
                widget.SetBall2Colour(resconstructColour);
            }
        }
    }
}