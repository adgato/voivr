using Compute;
using Depth;
using Interaction;
using Occlusion;
using PassthroughCameraSamples;
using PointCloud;
using Streaming;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Test
{
    public class Ablations : MonoBehaviour
    {
        [SerializeField] private ComputeShaders shaders;
        [SerializeField] private WebCamTextureManager webCam;
        [SerializeField] private Transform pointLight;
        [SerializeField] private Transform trackerTarget;
        [SerializeField] private int depthStepSize = 32;
        [SerializeField] private int voxelStepSize = 4;
        [SerializeField] private int depthCapacity = 4800;
        [SerializeField] private int voxelCapacity = 1000000;
        [SerializeField] private int noiseCapacity = 8192;
        [SerializeField] private int trackerCapacity = 8192;
        [SerializeField] private float padding = 0.2f;
        [SerializeField] private float voxelSize = 0.05f;
        [SerializeField] private Material pointCloudMat;
        [SerializeField] private Material voxelMat;
        [SerializeField] private Transform roomBoundPreview;
        [SerializeField] private MeshRenderer colourPreview;
        [SerializeField] private MeshRenderer noisePreview;
        [SerializeField] private PointColourWidget trackerWidget;
        [SerializeField] private VoivrPostProcess shadows;

        private NoiseModel noiseModel;
        private RoomBoundFinder roomBoundFinder;
        private DepthNormalGenerator depthNormalGenerator;
        private ColourTracker colourTracker;
        private PointCloudGen pointCloudGen;
        private RenderTexture rt;
        private ComputeBuffer image;
        private ComputePipeline nextImgCmd;

        private bool usingPointLight;

        private float noiseTimer;

        private bool depthInitialised;
        private bool voxelsInitialised;
        private bool toggleVoxels = true;
        private bool toggleTracker = false;
        private bool toggleUpdate = true;

        private enum AblationMode
        {
            IndirectLightVoxel = 0,
            DirectLightSaturated = 1,
            DirectLightShadow = 2,
            DirectLightPaper = 3,
            DirectLightGreyCard = 4,
            ShadowsPointLight = 5,
            ShadowsSSAO = 6,
            ShadowsBoth = 7,
            Noise = 8
        }

        private AblationMode mode = AblationMode.IndirectLightVoxel;

        private enum SetupMode
        {
            None,
            RoomBounds,
            Voxels,
            DirectLightSaturated,
            DirectLightShadow,
            DirectLightPaper,
            DirectLightGreyCard,
            NoiseModel,
            Complete
        }

        private SetupMode setupMode = SetupMode.None;
        private bool setupJustCompleted;

        private Vector4 saturatedData = Vector4.zero;
        private Vector4 shadowData = Vector4.zero;
        private Vector4 paperData = Vector4.zero;
        private Vector4 greyCardData = Vector4.zero;
        private Vector4 noiseData = Vector4.zero;

        private void AdvanceSetupMode()
        {
            if (!OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger))
                return;

            if (setupMode == SetupMode.Complete)
                return;

            SetupMode oldMode = setupMode;

            switch (setupMode)
            {
                case SetupMode.None:
                {
                    TryInitDepth();
                    setupMode = SetupMode.RoomBounds;
                    break;
                }
                case SetupMode.RoomBounds:
                {
                    InitCmd();
                    InitVoxels();
                    setupMode = SetupMode.Voxels;
                    break;
                }
                case SetupMode.Voxels:
                {
                    setupMode = SetupMode.DirectLightSaturated;
                    usingPointLight = false;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    InitColourTracker();
                    colourTracker.SetAlbedoMode(0.18f);
                    break;
                }
                case SetupMode.DirectLightSaturated:
                {
                    saturatedData = colourTracker.GetState();
                    setupMode = SetupMode.DirectLightShadow;
                    usingPointLight = true;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    colourTracker.SetShadowMode();
                    DebugOut.Log($"{nameof(saturatedData)} {saturatedData}");
                    break;
                }
                case SetupMode.DirectLightShadow:
                {
                    shadowData = colourTracker.GetState();
                    setupMode = SetupMode.DirectLightPaper;
                    usingPointLight = true;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    colourTracker.SetAlbedoMode(0.65f);
                    DebugOut.Log($"{nameof(shadowData)} {shadowData}");
                    break;
                }
                case SetupMode.DirectLightPaper:
                {
                    paperData = colourTracker.GetState();
                    setupMode = SetupMode.DirectLightGreyCard;
                    usingPointLight = true;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    colourTracker.SetAlbedoMode(0.18f);
                    DebugOut.Log($"{nameof(paperData)} {paperData}");
                    break;
                }
                case SetupMode.DirectLightGreyCard:
                {
                    greyCardData = colourTracker.GetState();
                    setupMode = SetupMode.NoiseModel;
                    InitNoise();
                    DebugOut.Log($"{nameof(greyCardData)} {greyCardData}");
                    break;
                }
                case SetupMode.NoiseModel:
                {
                    noiseData = noiseModel.GetState();
                    setupMode = SetupMode.Complete;
                    ApplyIndirectLightVoxel();
                    setupJustCompleted = true;
                    DebugOut.Log($"{nameof(noiseData)} {noiseData}");
                    break;
                }
            }

            DebugOut.Commit(oldMode.ToString());
        }

        private void UpdateSetupMode()
        {
            AdvanceSetupMode();
            switch (setupMode)
            {
                case SetupMode.None:
                {
                    break;
                }
                case SetupMode.RoomBounds:
                {
                    depthNormalGenerator.Update();
                    if (roomBoundFinder.TryGather())
                    {
                        roomBoundFinder.UpdateRoomBounds(padding: padding, iterations: 10);
                        roomBoundFinder.PreviewBounds(roomBoundPreview);
                    }

                    roomBoundFinder.DrawPointCloud(pointCloudMat);
                    break;
                }
                case SetupMode.Voxels:
                {
                    depthNormalGenerator.Update();
                    nextImgCmd.Invoke();
                    pointCloudGen.UpdateVoxels();
                    pointCloudGen.UpdateMips();
                    break;
                }
                case SetupMode.DirectLightSaturated:
                {
                    depthNormalGenerator.Update();
                    nextImgCmd.Invoke();
                    pointCloudGen.UpdateVoxels();
                    colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);
                    colourTracker.UpdateWithSaturatedMips(pointCloudGen);
                    break;
                }
                case SetupMode.DirectLightShadow:
                case SetupMode.DirectLightPaper:
                case SetupMode.DirectLightGreyCard:
                {
                    depthNormalGenerator.Update();
                    nextImgCmd.Invoke();
                    pointCloudGen.UpdateLightPos(pointLight.position);
                    colourTracker.UpdateLightPos(pointLight.position);
                    colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);
                    pointCloudGen.UpdateVoxels();
                    pointCloudGen.UpdateMips();
                    colourTracker.UpdateWithPointLight();
                    break;
                }
                case SetupMode.NoiseModel:
                {
                    nextImgCmd.Invoke();
                    noiseModel.Update();
                    break;
                }
                case SetupMode.Complete:
                {
                    break;
                }
            }
        }

        private void ApplyIndirectLightVoxel()
        {
            shadows.enabled = false;
            shadows.ShadowMode(0);
            usingPointLight = false;
            pointCloudGen.RemoveLightPos(usingPointLight);
            colourTracker.RestoreState(Vector3.zero, saturated: true);
            colourTracker.RestoreState(Vector4.zero, saturated: false);
            noiseModel.Reset();
        }

        private void AdvanceAblationMode()
        {
            if (!OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger))
                return;
            mode = (AblationMode)(((int)mode + 1) % 9);
            switch (mode)
            {
                case AblationMode.IndirectLightVoxel:
                {
                    ApplyIndirectLightVoxel();
                    DebugOut.Log("shadows off, pointLight off, saturated=1, direct=0, noise=0");
                    break;
                }
                case AblationMode.DirectLightSaturated:
                {
                    usingPointLight = false;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    colourTracker.RestoreState(Vector4.zero, saturated: false);
                    colourTracker.RestoreState(saturatedData, saturated: true);
                    DebugOut.Log($"pointLight off, saturated={saturatedData}, direct=0");
                    break;
                }
                case AblationMode.DirectLightShadow:
                {
                    usingPointLight = true;
                    pointCloudGen.RemoveLightPos(usingPointLight);
                    colourTracker.RestoreState(Vector3.zero, saturated: true);
                    colourTracker.RestoreState(shadowData, saturated: false);
                    DebugOut.Log($"pointLight on, saturated=1, direct={shadowData}");
                    break;
                }
                case AblationMode.DirectLightPaper:
                {
                    colourTracker.RestoreState(paperData, saturated: false);
                    DebugOut.Log($"direct={paperData}");
                    break;
                }
                case AblationMode.DirectLightGreyCard:
                {
                    colourTracker.RestoreState(greyCardData, saturated: false);
                    DebugOut.Log($"direct={greyCardData}");
                    break;
                }
                case AblationMode.ShadowsPointLight:
                {
                    shadows.enabled = true;
                    shadows.ShadowMode(1);
                    DebugOut.Log("Shadow On, SSAO off");
                    break;
                }
                case AblationMode.ShadowsSSAO:
                {
                    shadows.ShadowMode(2);
                    DebugOut.Log("Shadow off, SSAO on");
                    break;
                }
                case AblationMode.ShadowsBoth:
                {
                    shadows.ShadowMode(3);
                    DebugOut.Log("Shadow on, SSAO On");
                    break;
                }
                case AblationMode.Noise:
                {
                    ApplyIndirectLightVoxel();
                    // TODO
                    DebugOut.Log($"noise={noiseData}");
                    break;
                }
            }

            DebugOut.Commit(mode.ToString());
        }

        private void OnDestroy()
        {
            nextImgCmd?.Dispose();
            colourTracker?.Dispose();
            roomBoundFinder?.Dispose();
            pointCloudGen?.Dispose();
            depthNormalGenerator?.Dispose();
            image?.Dispose();
            noiseModel?.Dispose();
            if (rt) rt.Release();
        }

        private void TryInitDepth()
        {
            depthNormalGenerator ??= new DepthNormalGenerator(shaders);
            if (depthNormalGenerator.TrySetDepthParams())
            {
                depthInitialised = true;

                roomBoundFinder = new RoomBoundFinder(shaders, depthStepSize, depthCapacity);
                depthNormalGenerator.AddCommands();
            }
        }

        private void InitCmd()
        {
            rt = new RenderTexture(webCam.WebCamTexture.width, webCam.WebCamTexture.height, 0, webCam.WebCamTexture.graphicsFormat)
            {
                enableRandomWrite = true
            };
            rt.Create();
            image = new ComputeBuffer(rt.width * rt.height, sizeof(float) * 3);

            nextImgCmd = new ComputePipeline(shaders);
            nextImgCmd.Blit(webCam.WebCamTexture, rt);
            nextImgCmd.Copy(rt, image);
        }

        private void InitVoxels()
        {
            voxelsInitialised = true;
            pointCloudGen = new PointCloudGen(shaders, roomBoundFinder.GetBounds(), voxelSize, voxelCapacity, voxelStepSize, true);
            pointCloudGen.AddCommands(image);
            pointCloudGen.UpdateSaturatedColour(Vector3.zero);

            if (colourPreview)
            {
                RenderTexture colVis = new RenderTexture(rt);
                colVis.Create();
                nextImgCmd.Copy(image, colVis);
                colourPreview.sharedMaterial.mainTexture = colVis;
            }
        }

        private void InitNoise()
        {
            noiseModel = new NoiseModel(shaders, rt.width, rt.height, noiseCapacity);

            RenderTexture candVis = null;
            if (noisePreview)
            {
                candVis = new RenderTexture(rt.width / 32, rt.height / 32, 0, GraphicsFormat.R8G8B8A8_UNorm)
                {
                    enableRandomWrite = true,
                    filterMode = FilterMode.Point
                };
                candVis.Create();
                noisePreview.sharedMaterial.mainTexture = candVis;
            }

            noiseModel.AddCommands(image, candVis);
        }

        private void InitColourTracker()
        {
            colourTracker = new ColourTracker(shaders, trackerWidget, trackerCapacity);
            colourTracker.SetVoxels(pointCloudGen);
            colourTracker.UpdateLightPos(pointLight.position);
            colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);
            colourTracker.AddPointLightCommands(image);
        }

        private void LateUpdate()
        {
            UpdateSetupMode();
            if (setupMode == SetupMode.Complete)
            {
                if (setupJustCompleted)
                    setupJustCompleted = false;
                else
                    AdvanceAblationMode();
                depthNormalGenerator.Update();
                nextImgCmd.Invoke();
                pointCloudGen.UpdateVoxels();
                pointCloudGen.UpdateMips();
            }

            if (toggleVoxels ^= OVRInput.GetDown(OVRInput.Button.One))
                pointCloudGen?.DrawVoxels(voxelMat);

            if (voxelsInitialised && OVRInput.GetDown(OVRInput.Button.Two))
            {
                toggleTracker ^= true;
                trackerWidget.gameObject.SetActive(toggleTracker);
            }
        }
    }
}