using System;
using System.Collections.Generic;
using Streaming;
using Unity.Collections;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Compute
{
    public class ComputePipeline : IDisposable
    {
        private readonly CommandBuffer cmd;

        private Action callbacks = () => { };
        private readonly Stack<ComputeBuffer> callbackData = new();

        private const int GroupSize = 64;

        private static readonly int
            nPid = Shader.PropertyToID("n"),
            xPid = Shader.PropertyToID("x"),
            yPid = Shader.PropertyToID("y"),
            imageWidthPid = Shader.PropertyToID("imageWidth"),
            imageHeightPid = Shader.PropertyToID("imageHeight"),
            srcBid = Shader.PropertyToID("src"),
            destBid = Shader.PropertyToID("dest"),
            srcImageBid = Shader.PropertyToID("srcImage"),
            destImageBid = Shader.PropertyToID("destImage");

        private readonly int
            copyFromTextureKid,
            copyToTextureKid,
            clearTextureKid;

        private readonly int copyKid;
        private readonly ComputeShader copyShader;

        private ComputeShader usingShader;
        private int usingKernelKid;


        public void Dispose()
        {
            while (callbackData.TryPop(out ComputeBuffer buffer))
                buffer.Dispose();

            cmd.Dispose();
        }

        public ComputePipeline(ComputeShaders computeShaders, string name = "VOIVR")
        {
            if (computeShaders)
            {
                copyShader = computeShaders.Copy;
                copyKid = copyShader.FindKernel("Copy");
                copyFromTextureKid = copyShader.FindKernel("CopyFromTexture");
                copyToTextureKid = copyShader.FindKernel("CopyToTexture");
                clearTextureKid = copyShader.FindKernel("ClearTexture");
            }

            cmd = new CommandBuffer();
            cmd.name = name;
        }

        private static int ThreadGroups(int threads, int groupSize) => (threads + groupSize - 1) / groupSize;

        public void Invoke()
        {
            Graphics.ExecuteCommandBuffer(cmd);
            callbacks();
        }

        public void UsingKernel(ComputeShader shader, int kernelKid)
        {
            usingShader = shader;
            usingKernelKid = kernelKid;
        }

        public void BeginSample(ProfilerMarker name) => cmd.BeginSample(name);
        public void EndSample(ProfilerMarker name) => cmd.EndSample(name);

        public void SetInt(int nameID, int val) => cmd.SetComputeIntParam(usingShader, nameID, val);
        public void SetFloat(int nameID, float val) => cmd.SetComputeFloatParam(usingShader, nameID, val);
        public void SetGlobalFloat(int nameID, float val) => cmd.SetGlobalFloat(nameID, val);
        public void SetTexture(int nameID, RenderTexture texture) => cmd.SetComputeTextureParam(usingShader, usingKernelKid, nameID, texture);
        public void GenerateMips(RenderTexture texture) => cmd.GenerateMips(texture);
        public void SetBuffer(int nameID, ComputeBuffer buffer) => cmd.SetComputeBufferParam(usingShader, usingKernelKid, nameID, buffer);
        public void DispatchIndirect(ComputeBuffer args, uint offset) => cmd.DispatchCompute(usingShader, usingKernelKid, args, offset * sizeof(uint));
        public void DispatchDirect(int threadGroupsX) => cmd.DispatchCompute(usingShader, usingKernelKid, threadGroupsX, 1, 1);
        public void DispatchDirect(ComputeShader shader, int kernalID, int threadGroupsX) => cmd.DispatchCompute(shader, kernalID, threadGroupsX, 1, 1);

        public void Blit(Texture source, RenderTexture dest, Material passMat = null, int pass = -1, int depthSlice = -1)
        {
            cmd.Blit(source, dest, passMat, pass, depthSlice);
        }

        public void Copy(RenderTexture source, ComputeBuffer dest)
        {
            UsingKernel(copyShader, copyFromTextureKid);
            SetInt(imageWidthPid, source.width);
            SetInt(imageHeightPid, source.height);
            SetTexture(srcImageBid, source);
            SetBuffer(destBid, dest);
            DispatchDirect(ThreadGroups(source.width * source.height, GroupSize));
        }

        public void Copy(ComputeBuffer source, RenderTexture dest)
        {
            UsingKernel(copyShader, copyToTextureKid);
            SetInt(imageWidthPid, dest.width);
            SetInt(imageHeightPid, dest.height);
            SetBuffer(srcBid, source);
            SetTexture(destImageBid, dest);
            DispatchDirect(ThreadGroups(dest.width * dest.height, GroupSize));
        }

        public void Clear(RenderTexture target)
        {
            UsingKernel(copyShader, clearTextureKid);
            SetInt(imageWidthPid, target.width);
            SetInt(imageHeightPid, target.height);
            SetTexture(destImageBid, target);
            DispatchDirect(ThreadGroups(target.width * target.height, GroupSize));
        }

        public void AsyncReadback<T>(ComputeBuffer buffer, Action<T[]> callback) where T : struct
        {
#if UNITY_EDITOR
            Readback(buffer, callback);
#else
            T[] data = new T[buffer.count];
            cmd.RequestAsyncReadback(buffer, request =>
            {
                request.GetData<T>().CopyTo(data);
                if (!request.hasError)
                    callback(data);
            });
#endif
        }

        public void Readback<T>(ComputeBuffer buffer, Action<T[]> callback)
        {
            int byteSize = buffer.count * (buffer.stride / 4);
            ComputeBuffer copy = new ComputeBuffer(buffer.count, buffer.stride);

            UsingKernel(copyShader, copyKid);
            SetInt(nPid, byteSize);
            SetBuffer(xPid, buffer);
            SetBuffer(yPid, copy);
            DispatchDirect(ThreadGroups(byteSize, GroupSize));

            callbackData.Push(copy);
            callbacks += () =>
            {
                T[] data = new T[buffer.count];
                copy.GetData(data);
                callback(data);
            };
        }

        public void Callback(Action callback) => callbacks += callback;
        public void Callbacks() => callbacks();
    }
}