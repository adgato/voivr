using System;
using System.Threading.Tasks;
using Attributes;
using NativeWebSocket;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Boolean = Attributes.Boolean;

namespace Streaming
{
    public class PassthroughCameraStreamer : MonoBehaviour
    {
        private enum CameraStreamBehaviour
        {
            CaptureOnTriggerDown,
            CaptureAtFixedRate
        }

        [SerializeField] private WebCamTextureManager webCamTextureManager;

        [Header("Streaming Settings")] [SerializeField]
        private string serverUrl = "ws://IP_ADDRESS:PORT";

        [SerializeField] private bool autoStart = true;
        [SerializeField] private CameraStreamBehaviour cameraStreamBehaviour;
        [ShowWhen(enumFieldName = nameof(cameraStreamBehaviour), matches = (int)CameraStreamBehaviour.CaptureAtFixedRate)]
        [SerializeField] private float captureRate;

        [SerializeField] private Boolean captureDepth;
        [ShowWhen(enumFieldName = nameof(captureDepth), matches = (int)Boolean.True)]
        [SerializeField] private Material depthBlit;

        private WebSocket websocket;
        private bool isStreaming;
        private bool beginCapture = false;
        private float timer = 0;

        private RenderTexture colourRT;
        private RenderTexture depthRT;
        private Texture2D colourTexture;
        private Texture2D depthTexture;

        private async void Start()
        {
            if (autoStart)
                await ConnectToServer();
        }

        private void Update()
        {
            bool triggerDown = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger) || OVRInput.GetDown(OVRInput.Button.SecondaryIndexTrigger);

            // require one button press before any capturing begins
            if (!beginCapture && !triggerDown || !webCamTextureManager.WebCamTexture)
                return;
            beginCapture = true;

            if (!colourRT)
                InitTextures(webCamTextureManager.WebCamTexture, out colourRT, out colourTexture);

            if (captureDepth == Boolean.True && !depthRT)
                InitTextures(320, 320, GraphicsFormat.R32_SFloat, out depthRT, out depthTexture);

            switch (cameraStreamBehaviour)
            {
                case CameraStreamBehaviour.CaptureOnTriggerDown:
                {
                    if (triggerDown)
                    {
                        SendWebCam();
                        SendDepth();
                    }
                    break;
                }
                case CameraStreamBehaviour.CaptureAtFixedRate:
                {
                    timer += Time.deltaTime * captureRate;
                    if (timer > 1)
                    {
                        timer--;
                        SendWebCam();
                        SendDepth();
                    }
                    break;
                }
                default:
                    break;
            }
        }

        private void InitTextures(int width, int height, GraphicsFormat graphicsFormat, out RenderTexture rt, out Texture2D data)
        {
            rt = new RenderTexture(width, height, 0, graphicsFormat);
            rt.Create();
            data = new Texture2D(width, height, graphicsFormat, TextureCreationFlags.None);
            DebugOut.Log($"Allocated textures: {width}x{height}");
            DebugOut.Log($"Format: {graphicsFormat}");
            DebugOut.Commit(nameof(InitTextures));
        }

        private void InitTextures(Texture source, out RenderTexture rt, out Texture2D data)
        {
            InitTextures(source.width, source.height, source.graphicsFormat, out rt, out data);
        }

        private void SendWebCam()
        {
            Graphics.Blit(webCamTextureManager.WebCamTexture, colourRT);
            SendTexture(colourRT, colourTexture);
        }

        private void SendDepth()
        {
            if (captureDepth == Boolean.False)
                return;
            Graphics.Blit(null, depthRT, depthBlit);
            SendTexture(depthRT, depthTexture);
        }

        private void SendTexture(RenderTexture rt, Texture2D data)
        {
            if (!rt)
                return;

            RenderTexture.active = rt;
            data.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            data.Apply();
            RenderTexture.active = null;

            if (data.graphicsFormat == GraphicsFormat.R32_SFloat)
            {
                // reinterpret R32 as R8G8B8A8 for lossless encoding
                Texture2D packedTex = new Texture2D(data.width, data.height, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None);
                packedTex.SetPixelData(data.GetPixelData<float>(0), 0);
                packedTex.Apply();
                data = packedTex;
            }

            // Convert to PNG and queue
            byte[] pngBytes = data.EncodeToPNG();

            if (!isStreaming)
            {
                _ = ConnectToServer();
                // ignore capture this time
                return;
            }

            if (websocket?.State == WebSocketState.Open)
            {
                _ = SendFrameAsync(pngBytes);
            }
        }

        private async Task SendFrameAsync(byte[] pngData)
        {
            if (websocket?.State != WebSocketState.Open)
                return;

            try
            {
                FramePacket framePacket = new FramePacket
                {
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    dataSize = pngData.Length,
                    data = Convert.ToBase64String(pngData)
                };

                await websocket.SendText(JsonUtility.ToJson(framePacket));
            }
            catch (Exception e)
            {
                Debug.LogError($"Send failed: {e.Message}");
            }
        }

        private async Task ConnectToServer()
        {
            websocket = new WebSocket(serverUrl);

            websocket.OnOpen += () =>
            {
                Debug.Log("Connected to server");
                isStreaming = true;
            };

            websocket.OnError += e => Debug.LogError($"WebSocket error: {e}");
            websocket.OnClose += _ =>
            {
                Debug.Log("Disconnected from server");
                isStreaming = false;
            };

            await websocket.Connect();
        }

        private async void Disconnect()
        {
            isStreaming = false;
            if (websocket != null)
            {
                await websocket.Close();
                websocket = null;
            }
        }

        private void OnDestroy()
        {
            Disconnect();

            if (colourRT)
            {
                colourRT.Release();
                DestroyImmediate(colourRT);
            }

            if (colourTexture)
                DestroyImmediate(colourTexture);
        }
    }

    [Serializable]
    public class FramePacket
    {
        public long timestamp;
        public int dataSize;
        public string data;
    }
}