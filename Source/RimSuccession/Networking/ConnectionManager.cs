using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking.DTOs;
using Verse;

namespace RimSuccession.Networking
{
    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting
    }

    /// <summary>
    /// Central connection orchestrator. Singleton lifetime, created from the Mod instance.
    /// Owns the ApiClient and WebSocketClient and coordinates state between them.
    /// Thread marshaling: background tasks push into _mainThreadActions, drained on main thread.
    /// </summary>
    public class ConnectionManager
    {
        private static ConnectionManager _instance;
        public static ConnectionManager Instance => _instance ?? (_instance = new ConnectionManager());

        public ApiClient Api { get; }
        public WebSocketClient Socket { get; }
        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;

        public string RoomId { get; private set; }
        public string PlayerId { get; private set; }

        public event Action<ConnectionState> StateChanged;
        public event Action<ServerMessage> MessageReceived;

        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        public ConnectionManager()
        {
            Api = new ApiClient();
            Socket = new WebSocketClient();
            Socket.Connected += () => EnqueueMainThread(() => SetState(ConnectionState.Connected));
            Socket.Disconnected += ex => EnqueueMainThread(() =>
            {
                SetState(ConnectionState.Disconnected);
                if (ex != null)
                {
                    Log.Warning($"[{Constants.ModName}] WebSocket disconnected: {ex.Message}");
                }
            });
        }

        public void Configure(string serverUrl, string token, string roomId, string playerId)
        {
            Api.Configure(serverUrl, token);
            RoomId = roomId;
            PlayerId = playerId;
        }

        public async Task ConnectSocketAsync(string serverUrl, string token, string roomId)
        {
            SetState(ConnectionState.Connecting);
            try
            {
                var wsUrl = serverUrl.Replace("https://", "wss://").Replace("http://", "ws://").TrimEnd('/')
                            + $"/api/rooms/{roomId}/ws";
                await Socket.ConnectAsync(wsUrl, token);
            }
            catch (Exception ex)
            {
                EnqueueMainThread(() => SetState(ConnectionState.Disconnected));
                Log.Warning($"[{Constants.ModName}] WebSocket connect failed: {ex.Message}");
                throw;
            }
        }

        public async Task DisconnectAsync()
        {
            await Socket.DisconnectAsync();
            SetState(ConnectionState.Disconnected);
        }

        public void SendChat(string content)
        {
            if (!Socket.IsConnected) return;
            var payload = "{\"type\":\"chat\",\"content\":" + EscapeJsonString(content) + "}";
            Socket.Send(payload);
        }

        /// <summary>
        /// Called every frame/tick on the main thread to drain pending actions and WebSocket messages.
        /// </summary>
        public void PumpMainThread()
        {
            // Drain enqueued actions.
            while (_mainThreadActions.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception ex) { Log.Error($"[{Constants.ModName}] Main-thread action error: {ex}"); }
            }

            // Drain incoming WebSocket messages.
            while (Socket.TryDequeue(out var raw))
            {
                try
                {
                    var msg = Json.Deserialize<ServerMessage>(raw);
                    if (msg != null) MessageReceived?.Invoke(msg);
                }
                catch (Exception ex)
                {
                    Log.Warning($"[{Constants.ModName}] Failed to parse WS message: {ex.Message}");
                }
            }
        }

        public void EnqueueMainThread(Action action)
        {
            _mainThreadActions.Enqueue(action);
        }

        private void SetState(ConnectionState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private static string EscapeJsonString(string s)
        {
            if (s == null) return "null";
            var sb = new System.Text.StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append($"\\u{(int)c:x4}");
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
