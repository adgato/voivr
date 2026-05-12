using UnityEngine;

namespace Compute
{
    [CreateAssetMenu(fileName = "ComputeShaders", menuName = "voivr/ComputeShaders")]
    public class ComputeShaders : ScriptableObject
    {
        public ComputeShader Copy;
        public ComputeShader NoiseTiles;
        public ComputeShader NoiseEstimation;
        public ComputeShader LightProbe;
        public ComputeShader PointLightInverse;
        public ComputeShader EnvShadowMap;
        public ComputeShader ShadowMap;
        public ComputeShader RoomBoundFinder;
        public ComputeShader PointCloudGen;
        public ComputeShader PointCloudRaycast;
        public ComputeShader ColourTracker;

        public Material DepthBilateral;
        public Material DepthNormal;
    }
}