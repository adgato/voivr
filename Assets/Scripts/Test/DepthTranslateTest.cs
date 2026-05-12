using System;
using Compute;
using Depth;
using LightProbe;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Test
{
    public class DepthTranslateTest : MonoBehaviour
    {
        [SerializeField] private Texture2D previewDepth;
        [SerializeField] private ComputeShaders shaders;

        private DepthNormalGenerator depthNormalGenerator;
        private bool initialised;

        private void OnDestroy()
        {
            depthNormalGenerator?.Dispose();
            depthNormalGenerator = null;

            Application.onBeforeRender -= PreviewNormals;
        }

        public void PreviewNormals()
        {
            if (!initialised)
            {
                Texture2D depth;
#if UNITY_EDITOR
                depth = previewDepth;
                OnDestroy();
#else
                depth = null;
#endif
                depthNormalGenerator ??= new DepthNormalGenerator(shaders);
                if (depthNormalGenerator.TrySetDepthParams(depth))
                {
                    initialised = true;
                    depthNormalGenerator.AddCommands();
                }
                else
                    return;
            }

            depthNormalGenerator.Update();
        }

        private void Start()
        {
            Application.onBeforeRender += PreviewNormals;
        }
    }
}