using System;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using RimSuccession.Networking.DTOs;
using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// Main hub UI: create a new room, or join one via room code / magic link.
    /// </summary>
    public class Window_RoomBrowser : Window
    {
        private string _roomName = "";
        private string _roomCode = "";
        private string _password = "";
        private string _newRoomPassword = "";
        private int _turnLengthDays = 15;
        private string _status;
        private bool _busy;

        public override Vector2 InitialSize => new Vector2(620f, 520f);

        public Window_RoomBrowser()
        {
            doCloseX = true;
            draggable = true;
            forcePause = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            Text.Font = GameFont.Medium;
            listing.Label(Constants.ModName);
            Text.Font = GameFont.Small;

            var settings = RimSuccessionMod.Instance.Settings;
            listing.Label($"Logged in as: {settings.PlayerName}  |  Server: {settings.ServerUrl}");

            if (listing.ButtonText("Change name / server"))
            {
                Close();
                Find.WindowStack.Add(new Window_Login());
                listing.End();
                return;
            }

            listing.GapLine();
            listing.Gap();

            // === Create Room ===
            Text.Font = GameFont.Medium;
            listing.Label("Create a new room");
            Text.Font = GameFont.Small;

            listing.Label("Room name:");
            _roomName = listing.TextEntry(_roomName);

            listing.Label("Password (optional):");
            _newRoomPassword = listing.TextEntry(_newRoomPassword);

            listing.Label($"Turn length (days): {_turnLengthDays}");
            _turnLengthDays = (int)listing.Slider(_turnLengthDays, 1, 60);

            if (!_busy && listing.ButtonText("Create room"))
            {
                _ = CreateRoomAsync();
            }

            listing.GapLine();
            listing.Gap();

            // === Join Room ===
            Text.Font = GameFont.Medium;
            listing.Label("Join an existing room");
            Text.Font = GameFont.Small;

            listing.Label("Room code or magic link:");
            _roomCode = listing.TextEntry(_roomCode);

            listing.Label("Password (if required):");
            _password = listing.TextEntry(_password);

            if (!_busy && listing.ButtonText("Join room"))
            {
                _ = JoinRoomAsync();
            }

            if (_busy)
            {
                listing.Gap();
                listing.Label("Working...");
            }

            if (!string.IsNullOrEmpty(_status))
            {
                listing.Gap();
                GUI.color = Color.yellow;
                listing.Label(_status);
                GUI.color = Color.white;
            }

            listing.End();
        }

        private async Task CreateRoomAsync()
        {
            if (string.IsNullOrWhiteSpace(_roomName))
            {
                _status = "Room name is required.";
                return;
            }

            _busy = true;
            _status = null;

            var settings = RimSuccessionMod.Instance.Settings;
            var api = ConnectionManager.Instance.Api;
            api.Configure(settings.ServerUrl, null);

            try
            {
                var req = new CreateRoomRequest
                {
                    Name = _roomName.Trim(),
                    PlayerName = settings.PlayerName,
                    Password = string.IsNullOrEmpty(_newRoomPassword) ? null : _newRoomPassword,
                    Settings = new RoomSettings { TurnLengthDays = _turnLengthDays }
                };
                var resp = await api.CreateRoomAsync(req);
                await OnJoinedRoom(resp.RoomId, resp.RoomCode, resp.PlayerToken, resp.PlayerId);
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    _status = "Failed to create room: " + ShortMessage(ex);
                    _busy = false;
                });
            }
        }

        private async Task JoinRoomAsync()
        {
            var code = ExtractRoomCode(_roomCode);
            if (string.IsNullOrWhiteSpace(code))
            {
                _status = "Enter a room code.";
                return;
            }

            _busy = true;
            _status = null;

            var settings = RimSuccessionMod.Instance.Settings;
            var api = ConnectionManager.Instance.Api;
            api.Configure(settings.ServerUrl, null);

            try
            {
                var req = new JoinRoomRequest
                {
                    PlayerName = settings.PlayerName,
                    Password = string.IsNullOrEmpty(_password) ? null : _password
                };
                var resp = await api.JoinRoomAsync(code, req);
                await OnJoinedRoom(resp.RoomId, code, resp.PlayerToken, resp.PlayerId);
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    _status = "Failed to join room: " + ShortMessage(ex);
                    _busy = false;
                });
            }
        }

        private async Task OnJoinedRoom(string roomId, string roomCode, string token, string playerId)
        {
            var settings = RimSuccessionMod.Instance.Settings;
            settings.AuthToken = token;
            settings.CurrentRoomId = roomId;
            RimSuccessionMod.Instance.WriteSettings();

            ConnectionManager.Instance.Configure(settings.ServerUrl, token, roomId, playerId);

            try { await ConnectionManager.Instance.ConnectSocketAsync(settings.ServerUrl, token, roomId); }
            catch { /* will reconnect later; don't block UI */ }

            ConnectionManager.Instance.EnqueueMainThread(() =>
            {
                _busy = false;
                Close();
                Find.WindowStack.Add(new Window_RoomLobby(roomId, roomCode));
            });
        }

        /// <summary>
        /// Accepts either a raw 6-character code or a full magic-link URL.
        /// </summary>
        private static string ExtractRoomCode(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();
            int slash = input.LastIndexOf('/');
            if (slash >= 0 && slash < input.Length - 1)
            {
                return input.Substring(slash + 1).ToUpperInvariant();
            }
            return input.ToUpperInvariant();
        }

        private static string ShortMessage(Exception ex)
        {
            if (ex is ApiException api)
            {
                // Try to parse {"error":"..."} payload.
                try
                {
                    var err = Json.Deserialize<ErrorEnvelope>(api.Body);
                    if (err != null && !string.IsNullOrEmpty(err.Error)) return err.Error;
                }
                catch { }
                return $"HTTP {api.StatusCode}";
            }
            return ex.Message;
        }

        [System.Runtime.Serialization.DataContract]
        private class ErrorEnvelope
        {
#pragma warning disable CS0649 // assigned by deserialization via reflection
            [System.Runtime.Serialization.DataMember(Name = "error")]
            public string Error;
#pragma warning restore CS0649
        }
    }
}
