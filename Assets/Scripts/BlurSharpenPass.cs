using UnityEngine;

[RequireComponent(typeof(Camera))]
public class BlurSharpenPass : MonoBehaviour
{
    private static readonly int tempTexBid = Shader.PropertyToID("_TempTex");
    [SerializeField] private Material blurSharpen;

    private bool enable;

    public void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        RenderTextureDescriptor desc = source.descriptor;
        desc.depthBufferBits = 0;

        RenderTexture blur3 = RenderTexture.GetTemporary(desc);
        RenderTexture blur5 = RenderTexture.GetTemporary(desc);
        blurSharpen.SetTexture(tempTexBid, blur5);

        Graphics.Blit(source, blur3, blurSharpen, 0);
        Graphics.Blit(source, blur5, blurSharpen, 1);
        Graphics.Blit(blur3, destination, blurSharpen, 2);

        RenderTexture.ReleaseTemporary(blur3);
        RenderTexture.ReleaseTemporary(blur5);
    }

    public void OnRenderImageFast(RenderTexture source, RenderTexture destination)
    {
        Graphics.Blit(source, destination, blurSharpen, 3);
    }
}