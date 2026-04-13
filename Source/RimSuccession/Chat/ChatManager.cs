using System;
using System.Collections.Generic;
using RimSuccession.Core;
using RimSuccession.Networking;
using RimSuccession.Networking.DTOs;
using Verse;

namespace RimSuccession.Chat
{
    /// <summary>
    /// Tracks chat message history and bridges between the WebSocket and the Chat UI.
    /// Singleton — one chat history per mod session.
    /// </summary>
    public class ChatManager
    {
        public class ChatEntry
        {
            public string PlayerName;
            public string Content;
            public int TickReceived;
            public bool IsSystem;
        }

        private const int MaxHistory = 200;

        private static ChatManager _instance;
        public static ChatManager Instance => _instance ?? (_instance = new ChatManager());

        private readonly List<ChatEntry> _history = new List<ChatEntry>();
        public IReadOnlyList<ChatEntry> History => _history;

        public event Action<ChatEntry> MessageReceived;

        public int UnreadCount { get; private set; }

        private ChatManager()
        {
            ConnectionManager.Instance.MessageReceived += OnServerMessage;
        }

        private void OnServerMessage(ServerMessage msg)
        {
            if (msg?.Type == null) return;
            switch (msg.Type)
            {
                case "chat_message":
                    HandleChat(msg);
                    break;
                case "player_joined":
                    AddSystem("A player joined the room.");
                    break;
                case "player_left":
                    AddSystem("A player left the room.");
                    break;
                case "turn_started":
                    AddSystem("A new turn has started.");
                    break;
                case "turn_ended":
                    AddSystem("A turn ended.");
                    break;
            }
        }

        private void HandleChat(ServerMessage msg)
        {
            // Payload is an object; re-serialize and re-deserialize to typed form.
            var raw = Json.Serialize(msg.Payload);
            var payload = Json.Deserialize<ChatPayload>(raw);
            if (payload == null) return;

            var entry = new ChatEntry
            {
                PlayerName = payload.PlayerName,
                Content = payload.Content,
                TickReceived = GenTicks.TicksGame,
                IsSystem = false
            };
            Append(entry);
        }

        private void AddSystem(string text)
        {
            Append(new ChatEntry
            {
                PlayerName = "System",
                Content = text,
                TickReceived = GenTicks.TicksGame,
                IsSystem = true
            });
        }

        private void Append(ChatEntry entry)
        {
            _history.Add(entry);
            if (_history.Count > MaxHistory)
            {
                _history.RemoveAt(0);
            }
            UnreadCount++;
            MessageReceived?.Invoke(entry);
        }

        public void MarkRead() => UnreadCount = 0;

        public void Send(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.Length > 2000) text = text.Substring(0, 2000);
            ConnectionManager.Instance.SendChat(text);
        }
    }
}
