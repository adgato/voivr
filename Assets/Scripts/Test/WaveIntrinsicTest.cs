using Compute;
using Streaming;
using UnityEngine;
using UnityEngine.Rendering;

namespace Test
{
    public class WaveIntrinsicsTest : MonoBehaviour
    {
        public ComputeShader testShader;
    
        void Start()
        {
            TestMips();
            TestWaveIntrinsics();
        }

        public void TestMips()
        {
            if (testShader == null)
            {
                Debug.LogError("Compute shader not assigned!");
                return;
            }

            Vector3Int roomSize = new Vector3Int(64, 64, 64);
            RenderTexture voxelMipMap = new RenderTexture(roomSize.x, roomSize.y, 0, RenderTextureFormat.ARGBHalf)
            {
                dimension = TextureDimension.Tex3D,
                volumeDepth = roomSize.z,
                useMipMap = true,
                autoGenerateMips = false,
                enableRandomWrite = true
            };
            voxelMipMap.Create();

            // Fill base mip level (mip 0) with a gradient pattern
            int fillKernel = testShader.FindKernel("Fill3DTexture");
            testShader.SetTexture(fillKernel, "VoxelTexture", voxelMipMap); // mip level 0
            testShader.SetInts("TextureSize", roomSize.x, roomSize.y, roomSize.z);
            testShader.Dispatch(fillKernel, roomSize.x / 8, roomSize.y / 8, roomSize.z / 8);

            // Generate mips
            using ComputePipeline cmd = new ComputePipeline(null);
            cmd.GenerateMips(voxelMipMap);
            cmd.Invoke();
            DebugOut.Log($"Generated mips for 3D texture. Mip count: {voxelMipMap.mipmapCount}");

            // Sample from mip level 1 to verify it was generated
            int sampleKernel = testShader.FindKernel("Sample3DTexture");
            ComputeBuffer resultBuffer = new ComputeBuffer(4, sizeof(float) * 4); // 4 RGBA values

            testShader.SetTexture(sampleKernel, "VoxelTexture", voxelMipMap, 1); // mip level 1
            testShader.SetInts("TextureSize", roomSize.x / 2, roomSize.y / 2, roomSize.z / 2); // mip 1 is half size
            testShader.SetBuffer(sampleKernel, "ResultBuffer", resultBuffer);
            testShader.Dispatch(sampleKernel, 1, 1, 1);

            // Read back and verify results
            Vector4[] results = new Vector4[4];
            resultBuffer.GetData(results);

            DebugOut.Log("Mip Level 1 Sample Results:");
            for (int i = 0; i < results.Length; i++)
            {
                DebugOut.Log($"  Sample {i}: {results[i]}");
            }

            // Cleanup
            resultBuffer.Release();
            voxelMipMap.Release();

            DebugOut.Commit(nameof(TestMips));
        }
    
        public void TestWaveIntrinsics()
        {
            if (testShader == null)
            {
                Debug.LogError("Compute shader not assigned!");
                return;
            }
        
            int kernelIndex = testShader.FindKernel("TestWaveIntrinsics");
        
            // Create test data
            int numThreads = 256;
            float[] inputData = new float[numThreads];

            // Create buffers
            ComputeBuffer inputBuffer = new ComputeBuffer(numThreads, sizeof(float));
            ComputeBuffer waveSumsBuffer = new ComputeBuffer(numThreads, sizeof(float));
            ComputeBuffer debugBuffer = new ComputeBuffer(5, sizeof(uint));
        
            inputBuffer.SetData(inputData);
        
            // Bind buffers
            testShader.SetBuffer(kernelIndex, "InputBuffer", inputBuffer);
            testShader.SetBuffer(kernelIndex, "WaveSums", waveSumsBuffer);
            testShader.SetBuffer(kernelIndex, "DebugInfo", debugBuffer);
        
            // Dispatch (256 threads / 64 threads per group = 4 groups)
            testShader.Dispatch(kernelIndex, 4, 1, 1);
        
            // Read back results
            float[] results = new float[numThreads];
            inputBuffer.GetData(results);
        
            float[] waveSums = new float[numThreads];
            waveSumsBuffer.GetData(waveSums);
        
            uint[] debugInfo = new uint[5];
            debugBuffer.GetData(debugInfo);

            DebugOut.LogRange(i => $"data[{i}] {results[i]}", results.Length);
            DebugOut.Commit(nameof(WaveIntrinsicsTest));
        
            // Cleanup
            inputBuffer.Release();
            waveSumsBuffer.Release();
            debugBuffer.Release();
        }
    }
}