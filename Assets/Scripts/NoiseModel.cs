using System;
using Compute;
using Interaction;
using Streaming;
using UnityEngine;

public class NoiseModel : IDisposable
{
    // assuming subgroupsize <= 64. its 64 on Quest 3.

    private static readonly int
        srcBid = Shader.PropertyToID("src"),
        src2Bid = Shader.PropertyToID("src2"),
        destBid = Shader.PropertyToID("dest"),
        dest2Bid = Shader.PropertyToID("dest2"),
        candidateTilesBid = Shader.PropertyToID("candidateTiles"),
        indirectArgsBid = Shader.PropertyToID("indirectArgs"),
        rwUintBid = Shader.PropertyToID("rwUint"),
        rUintBid = Shader.PropertyToID("rUint"),
        rwFloat3Bid = Shader.PropertyToID("rwFloat3"),
        tileMetricsBid = Shader.PropertyToID("tileMetrics"),
        destImageBid = Shader.PropertyToID("destImage");

    private static readonly int
        sumDirPid = Shader.PropertyToID("sumDir"),
        imageWidthPid = Shader.PropertyToID("imageWidth"),
        imageHeightPid = Shader.PropertyToID("imageHeight"),
        tileWidthPid = Shader.PropertyToID("tileWidth"),
        tileHeightPid = Shader.PropertyToID("tileHeight"),
        candidateCapacityPid = Shader.PropertyToID("candidateCapacity"),
        _NoiseAlphaPid = Shader.PropertyToID("_NoiseAlpha"),
        _NoiseBetaPid = Shader.PropertyToID("_NoiseBeta");

    private const int
        ReduceGroupThreads = 0,
        GroupThreads = 1,
        OneThreads = 2,
        GroupSize = 64,
        ReduceGroupSize = 1024,
        CandidateStart = 0,
        CandidateEnd = 1,
        NoiseAlpha = 0,
        NoiseBeta = 1,
        SumVar = 2,
        SumWeight = 3,
        SumMeanVar = 4,
        SumWeightMean = 5,
        SumWeightMean2 = 6;

    private readonly int
        tileCandidateMeanVarKid,
        tileGradMinMaxKid,
        tileMetricsKid,
        selectCandidatesKid,
        updateCandidateStateKid,
        updateNoiseModelStateKid,
        previewCandidatesKid;

    private ComputePipeline cmd;

    private readonly ComputeShader
        reduction,
        controlFlow;

    private readonly int
        imageWidth,
        imageHeight,
        tileCount,
        candidateCapacity;

    private readonly ComputeBuffer
        temp1,
        temp2,
        temp3,
        tileMetrics,
        means,
        vars,
        candidateTiles,
        uints,
        float3s,
        indirectArgs;


    public void Dispose()
    {
        cmd?.Dispose();
        temp1?.Dispose();
        temp2?.Dispose();
        temp3?.Dispose();
        tileMetrics?.Dispose();
        means?.Dispose();
        vars?.Dispose();
        candidateTiles?.Dispose();
        uints?.Dispose();
        float3s?.Dispose();
        indirectArgs?.Dispose();
    }

    private static int ThreadGroups(int threads, int groupSize) => (threads + groupSize - 1) / groupSize;

    public NoiseModel(ComputeShaders shaders, int imageWidth, int imageHeight, int capacity = 8192)
    {
        cmd = new ComputePipeline(shaders, "Noise Model");
        reduction = shaders.NoiseTiles;
        controlFlow = shaders.NoiseEstimation;

        this.imageWidth = imageWidth;
        this.imageHeight = imageHeight;
        int imageSize = imageWidth * imageHeight;

        tileCount = ThreadGroups(imageSize, ReduceGroupSize);

        candidateCapacity = capacity;

        tileCandidateMeanVarKid = reduction.FindKernel("TileCandidateMeanVar");
        tileGradMinMaxKid = reduction.FindKernel("TileGradMinMax");
        tileMetricsKid = reduction.FindKernel("TileMetrics");
        selectCandidatesKid = controlFlow.FindKernel("SelectCandidates");
        updateCandidateStateKid = controlFlow.FindKernel("UpdateCandidateState");
        updateNoiseModelStateKid = controlFlow.FindKernel("UpdateNoiseModelState");
        previewCandidatesKid = controlFlow.FindKernel("PreviewCandidates");

        const int sizeof_float3 = sizeof(float) * 3;

        temp1 = new ComputeBuffer(imageSize, sizeof_float3);
        temp2 = new ComputeBuffer(imageSize, sizeof_float3);
        temp3 = new ComputeBuffer(imageSize, sizeof_float3);

        tileMetrics = new ComputeBuffer(tileCount, sizeof_float3);

        means = new ComputeBuffer(candidateCapacity, sizeof_float3);
        Vector3[] meansData = new Vector3[means.count];
        Array.Fill(meansData, Vector3.one);
        means.SetData(meansData);

        vars = new ComputeBuffer(candidateCapacity, sizeof_float3);
        vars.SetData(new Vector3[vars.count]);

        candidateTiles = new ComputeBuffer(candidateCapacity, sizeof(uint));
        candidateTiles.SetData(new uint[candidateTiles.count]);

        indirectArgs = new ComputeBuffer(3, sizeof(uint) * 3, ComputeBufferType.IndirectArguments);
        Vector3Int[] data = new Vector3Int[indirectArgs.count];
        Array.Fill(data, Vector3Int.one);
        indirectArgs.SetData(data);

        uints = new ComputeBuffer(2, sizeof(uint));
        uints.SetData(new uint[uints.count]);

        float3s = new ComputeBuffer(7, sizeof(float) * 3);
        Vector3[] floatData = new Vector3[float3s.count];
        floatData[0] = Vector3.one;
        floatData[1] = Vector3.one;
        float3s.SetData(floatData);

        SetConstants();
    }

    private void SetConstants()
    {
        // constant parameter values

        reduction.SetInt(imageWidthPid, imageWidth);
        reduction.SetInt(imageHeightPid, imageHeight);
        reduction.SetInt(candidateCapacityPid, candidateCapacity);

        controlFlow.SetInt(candidateCapacityPid, candidateCapacity);
        controlFlow.SetInt(tileWidthPid, imageWidth / 32);
        controlFlow.SetInt(tileHeightPid, imageHeight / 32);

        // constant buffer bindings

        controlFlow.SetBuffer(selectCandidatesKid, tileMetricsBid, tileMetrics);
        controlFlow.SetBuffer(selectCandidatesKid, candidateTilesBid, candidateTiles);
        controlFlow.SetBuffer(selectCandidatesKid, rwUintBid, uints);

        controlFlow.SetBuffer(updateCandidateStateKid, rwUintBid, uints);
        controlFlow.SetBuffer(updateCandidateStateKid, candidateTilesBid, candidateTiles);
        controlFlow.SetBuffer(updateCandidateStateKid, indirectArgsBid, indirectArgs);

        controlFlow.SetBuffer(updateNoiseModelStateKid, candidateTilesBid, candidateTiles);
        controlFlow.SetBuffer(updateNoiseModelStateKid, rwUintBid, uints);
        controlFlow.SetBuffer(updateNoiseModelStateKid, rwFloat3Bid, float3s);

        controlFlow.SetBuffer(previewCandidatesKid, rUintBid, uints);
        controlFlow.SetBuffer(previewCandidatesKid, candidateTilesBid, candidateTiles);

        reduction.SetBuffer(tileCandidateMeanVarKid, rUintBid, uints);
        reduction.SetBuffer(tileCandidateMeanVarKid, candidateTilesBid, candidateTiles);

        reduction.SetBuffer(tileMetricsKid, rUintBid, uints);
        reduction.SetBuffer(tileMetricsKid, rwFloat3Bid, float3s);

        reduction.SetBuffer(tileMetricsKid, srcBid, means);
        reduction.SetBuffer(tileMetricsKid, src2Bid, vars);

        Shader.SetGlobalVector(_NoiseAlphaPid, Vector4.one);
        Shader.SetGlobalVector(_NoiseBetaPid, Vector4.one);
    }

    private enum DispatchMode
    {
        Direct,
        Indirect
    };

    private void Reduce(DispatchMode mode, int kernelId, ComputeBuffer src, ComputeBuffer dest, ComputeBuffer src2 = null, ComputeBuffer dest2 = null)
    {
        reduction.SetBuffer(kernelId, srcBid, src);
        reduction.SetBuffer(kernelId, destBid, dest);
        if (src2 != null) reduction.SetBuffer(kernelId, src2Bid, src2);
        if (dest2 != null) reduction.SetBuffer(kernelId, dest2Bid, dest2);

        cmd.UsingKernel(reduction, kernelId);
        if (mode == DispatchMode.Direct)
            cmd.DispatchDirect(ThreadGroups(imageWidth * imageHeight, ReduceGroupSize));
        else
            cmd.DispatchIndirect(indirectArgs, ReduceGroupThreads * 3);
    }

    private void AddNewCandidates(float sumDir)
    {
        cmd.UsingKernel(reduction, tileMetricsKid);
        cmd.SetFloat(sumDirPid, sumDir);
        cmd.DispatchIndirect(indirectArgs, OneThreads * 3);
    }

    private GrabbableSlider[] sliders;
    public void SetSliders(GrabbableSlider[] sliders) => this.sliders = sliders;

    public Vector4 GetState() => Shader.GetGlobalVector(_NoiseAlphaPid);
    public void Reset()
    {
        Shader.SetGlobalVector(_NoiseAlphaPid, Vector4.zero);
        Shader.SetGlobalVector(_NoiseBetaPid, Vector4.zero);
    }

    public void AddCommands(ComputeBuffer image, RenderTexture previewTarget = null)
    {
        this.cmd = cmd;

        // grad min max
        Reduce(DispatchMode.Direct, tileGradMinMaxKid, src: image, dest: tileMetrics);

        // select candidates
        cmd.DispatchDirect(controlFlow, selectCandidatesKid, ThreadGroups(tileCount, GroupSize));
        cmd.DispatchDirect(controlFlow, updateCandidateStateKid, 1);

        // preview selected candidates
        if (previewTarget)
        {
            cmd.Clear(previewTarget);
            cmd.UsingKernel(controlFlow, previewCandidatesKid);
            cmd.SetTexture(destImageBid, previewTarget);
            cmd.DispatchIndirect(indirectArgs, ReduceGroupThreads * 3);
        }

        // subtract old data
        AddNewCandidates(-1);

        // calculate new data
        Reduce(DispatchMode.Indirect, tileCandidateMeanVarKid, src: image, dest: means, dest2: vars);

        // add new data
        AddNewCandidates(1);

        cmd.DispatchDirect(controlFlow, updateNoiseModelStateKid, 1);

        cmd.AsyncReadback<Vector3>(float3s, data =>
        {
            if (sliders != null)
            {
                sliders[0].value = data[NoiseAlpha].x;
                sliders[1].value = data[NoiseAlpha].y;
                sliders[2].value = data[NoiseAlpha].z;
            }
            Shader.SetGlobalVector(_NoiseAlphaPid, data[NoiseAlpha]);
            Shader.SetGlobalVector(_NoiseBetaPid, data[NoiseBeta]);
            // Debug.Log($"{data[NoiseAlpha].x} {data[NoiseAlpha].x} {data[NoiseAlpha].z}");
        });
    }

    public void Update() => cmd.Invoke();
}