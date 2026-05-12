using Compute;
using Depth;
using Interaction;
using Occlusion;
using PassthroughCameraSamples;
using PointCloud;
using Streaming;
using Test;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

public class Voivr : MonoBehaviour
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
    [SerializeField] private Texture2D depthImage;
    [SerializeField] private Texture2D testImage;
    [SerializeField] private Transform roomBoundPreview;
    [SerializeField] private GrabbableSlider[] sliders;
    [SerializeField] private MeshRenderer colourPreview;
    [SerializeField] private MeshRenderer noisePreview;
    [SerializeField] private PointColourWidget trackerWidget;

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
        // noiseModel.SetSliders(sliders);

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
        colourTracker.SetAlbedoMode(0.18f);
        // colourTracker.SetShadowMode();
        colourTracker.SetVoxels(pointCloudGen);
        colourTracker.UpdateLightPos(pointLight.position);
        colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);

        usingPointLight = false;
        if (!usingPointLight)
            colourTracker.RestoreState(Vector4.one, saturated: false);

        colourTracker.AddPointLightCommands(image);
    }

    private void LateUpdate()
    {
        bool proceed = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger);

        if (!depthInitialised && proceed)
        {
            TryInitDepth();
            proceed = false;
        }

        if (depthInitialised)
        {
            depthNormalGenerator.Update();
        }

        if (voxelsInitialised && (toggleUpdate ^= proceed))
        {
            nextImgCmd.Invoke();
            if (Time.frameCount % 2 == 0)
                UpdateVoxels();
            else
                noiseModel.Update();
        }

        if (depthInitialised && !voxelsInitialised)
        {
            if (roomBoundFinder.TryGather())
            {
                roomBoundFinder.UpdateRoomBounds(padding: padding, iterations: 10);
                roomBoundFinder.PreviewBounds(roomBoundPreview);
            }

            roomBoundFinder.DrawPointCloud(pointCloudMat);

            if (proceed)
            {
                voxelsInitialised = true;
                InitCmd();
                InitVoxels();
                InitNoise();
                InitColourTracker();
                pointCloudGen.RemoveLightPos(usingPointLight);
            }
        }

        if (toggleVoxels ^= OVRInput.GetDown(OVRInput.Button.One))
            pointCloudGen?.DrawVoxels(voxelMat);

        if (OVRInput.GetDown(OVRInput.Button.Four))
        {
            DebugOut.Log($"Light:\t {colourTracker.GetState().x} {colourTracker.GetState().y} {colourTracker.GetState().z}");
            DebugOut.Log($"Distance:\t {(trackerTarget.position - pointLight.position).magnitude}");
            DebugOut.Commit("Light Measurement");
        }


        if (voxelsInitialised)
            trackerWidget.gameObject.SetActive(toggleTracker);
    }

    private void UpdateVoxels()
    {
        if (usingPointLight)
        {
            pointCloudGen.UpdateLightPos(pointLight.position);
        }

        pointCloudGen.UpdateVoxels();

        bool prevState = toggleTracker;
        if (toggleTracker ^= OVRInput.GetDown(OVRInput.Button.Two))
        {
            if (!prevState)
                colourTracker.ResetTracking();

            colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);
            if (usingPointLight)
            {
                pointCloudGen.UpdateMips();
                colourTracker.UpdateLightPos(pointLight.position);
                colourTracker.UpdateWithPointLight();
            }
            else
            {
                colourTracker.UpdateWithSaturatedMips(pointCloudGen);
            }
        }
        else
        {
            pointCloudGen.UpdateMips();
        }

        if (sliders != null)
        {
            sliders[0].value = colourTracker.GetState().x;
            sliders[1].value = colourTracker.GetState().y;
            sliders[2].value = colourTracker.GetState().z;
        }
    }

    public void VisualiseVoxels()
    {
        OnDestroy();

        depthNormalGenerator = new DepthNormalGenerator(shaders);
        depthNormalGenerator.TrySetDepthParams(depthImage);
        depthNormalGenerator.AddCommands();

        nextImgCmd = new ComputePipeline(shaders);

        rt = new RenderTexture(testImage.width, testImage.height, 0, testImage.graphicsFormat)
        {
            enableRandomWrite = true
        };
        rt.Create();
        image = new ComputeBuffer(rt.width * rt.height, sizeof(float) * 3);

        nextImgCmd.Blit(testImage, rt);
        nextImgCmd.Copy(rt, image);

        noiseModel = new NoiseModel(shaders, testImage.width, testImage.height);
        noiseModel.AddCommands(image);

        pointCloudGen = new PointCloudGen(shaders, roomBoundPreview.worldToLocalMatrix, voxelSize, voxelCapacity, voxelStepSize, true);
        pointCloudGen.AddCommands(image);
        pointCloudGen.UpdateSaturatedColour(Vector3.zero);

        colourTracker = new ColourTracker(shaders, trackerWidget, trackerCapacity);
        colourTracker.SetAlbedoMode(0.18f);
        colourTracker.SetVoxels(pointCloudGen);
        colourTracker.UpdateLightPos(pointLight.position);
        colourTracker.UpdateTarget(trackerTarget.position, trackerTarget.localScale.x * 0.5f);
        colourTracker.AddPointLightCommands(image);

        nextImgCmd.Invoke();
        depthNormalGenerator.Update();
        noiseModel.Update();
        pointCloudGen.UpdateVoxels();
        pointCloudGen.UpdateMips();
        colourTracker.UpdateWithPointLight();
    }
}