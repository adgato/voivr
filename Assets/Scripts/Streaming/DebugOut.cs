using System;
using System.Linq;
using System.Threading.Tasks;
using NativeWebSocket;
using UnityEngine;

namespace Streaming
{
    public class DebugOut : MonoBehaviour
    {
        private const string DefaultColour = "\u001b[37m"; // White
        private const string TimeColour = "\u001b[34m"; // Blue
        private const string StatsColour = "\u001b[36m"; // Cyan
        private const string ProgressColour = "\u001b[32m"; // Green
        private const string HeaderColour = "\u001b[35m"; // Magenta
        private const string ErrorColour = "\u001b[31m"; // Red
        private const string NoticeColour = "\u001b[33m"; // Yellow

        private const string ResetColour = "\u001b[0m"; // Reset

        private static string commit = "";
        private static string commitMessage = "";

        private static DateTime commitStartTime;

        [SerializeField] private string serverUrl = "ws://IP_ADDRESS:PORT";


        private WebSocket websocket;
        private bool isStreaming = false;

        private string text;

#if !UNITY_EDITOR
        private async void Start()
        {
            await ConnectToServer();
        }

        private void Update()
        {
            if (!string.IsNullOrEmpty(commitMessage))
            {
                if (StreamMessage(commitMessage))
                    commitMessage = "";
            }
        }
#endif

        /// <summary>
        /// Removes common leading whitespace from a multi-line string.
        /// </summary>
        public static string RemoveIndent(string message)
        {
            if (string.IsNullOrEmpty(message))
                return message;

            string[] lines = message.Split('\n');

            int startIndex = 0;
            int endIndex = lines.Length;

            if (lines.Length > 0 && string.IsNullOrWhiteSpace(lines[0]))
                startIndex = 1;
            if (lines.Length > 0 && string.IsNullOrWhiteSpace(lines[^1]))
                endIndex = lines.Length - 1;

            int minIndent = int.MaxValue;
            for (int i = startIndex; i < endIndex; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                int indent = lines[i].TakeWhile(char.IsWhiteSpace).Count();
                minIndent = Math.Min(minIndent, indent);
            }

            if (minIndent == int.MaxValue)
                return string.Empty;

            for (int i = startIndex; i < endIndex; i++)
            {
                if (lines[i].Length >= minIndent)
                    lines[i] = lines[i][minIndent..];
            }

            return string.Join('\n', lines[startIndex..endIndex]);
        }

        public static void Log(object message) => LogColour(message, DefaultColour);
        public static void LogStats(object message) => LogColour(message, StatsColour);
        public static void LogProgress(object message) => LogColour(message, ProgressColour);
        public static void LogHeader(object message) => LogColour(message, HeaderColour);
        public static void LogError(object message) => LogColour(message, ErrorColour);
        public static void LogNotice(object message) => LogColour(message, NoticeColour);

        private static string ColouredText(object message, string colour) => $"{colour}{message}{ResetColour}";

        private static void LogRaw(string message)
        {
            if (commit == "")
                commitStartTime = DateTime.Now;
            commit += message;
        }

        private static void LogColour(object message, string colour)
        {
            LogRaw(ColouredText(message, colour) + "\n");
        }

        public static void LogRange(Func<int, string> toString, int range)
        {
            LogStats(string.Join("\n", Enumerable.Range(0, range).Select(toString)));
        }

        public static void Commit(string title = "")
        {
            if (string.IsNullOrEmpty(commit) && string.IsNullOrEmpty(title))
                return;
            string startTimeStamp = ColouredText(commitStartTime.ToString("HH:mm:ss"), TimeColour);
            string endTimeStamp = ColouredText(DateTime.Now.ToString("HH:mm:ss"), TimeColour);
            commitMessage += $"\n\n[{startTimeStamp}] {ColouredText(title, HeaderColour)}\n{commit}[{endTimeStamp}]";
            commit = "";

#if UNITY_EDITOR
            Debug.Log(commitMessage);
            commitMessage = "";
#endif
        }

        private bool StreamMessage(string message)
        {
            if (!isStreaming)
            {
                _ = ConnectToServer();
                return false;
            }

            if (websocket?.State == WebSocketState.Open)
            {
                _ = SendFrameAsync(message);
                return true;
            }

            return false;
        }

        private async Task SendFrameAsync(string message)
        {
            if (websocket?.State != WebSocketState.Open)
                return;

            try
            {
                var framePacket = new FramePacket
                {
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    dataSize = message.Length,
                    data = message
                };

                await websocket.SendText(JsonUtility.ToJson(framePacket));
            }
            catch
            {
                // ignored
            }
        }

        private async Task ConnectToServer()
        {
            websocket = new WebSocket(serverUrl);

            websocket.OnOpen += () => {
                isStreaming = true;
            };

            websocket.OnClose += _ => {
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
        }
    }
}