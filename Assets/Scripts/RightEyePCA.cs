using System.Collections;
using System.Collections.Generic;
using PassthroughCameraSamples;
using UnityEngine;

public class RightEyePCA : MonoBehaviour
{
    private static readonly int RenderTex = Shader.PropertyToID("_RenderTex");
    private static readonly int ColourCorrect = Shader.PropertyToID("_ColourCorrect");

    [Header("Camera Settings")]
    public WebCamTextureManager webCamTextureManager;

    public Material rightEyePreviewMat;
    // Pre-allocated textures
    private RenderTexture renderTexture;
    private Texture2D texture2D;

    public bool showPreview = true;
    private bool webcamTexSet = false;

    private bool colourCorrect = false;

    void Update()
    {
        if (!webcamTexSet && showPreview && rightEyePreviewMat && webCamTextureManager?.WebCamTexture)
        {
            rightEyePreviewMat.SetTexture(RenderTex, webCamTextureManager.WebCamTexture);
            webcamTexSet = true;
        }

        if (OVRInput.GetDown(OVRInput.Button.SecondaryIndexTrigger))
        {
            colourCorrect ^= true;
            rightEyePreviewMat.SetInteger(ColourCorrect, colourCorrect ? 1 : 0);
        }

    }

    void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        if (showPreview && rightEyePreviewMat)
            Graphics.Blit(source, destination, rightEyePreviewMat);
        else
            Graphics.Blit(source, destination);
    }


}
