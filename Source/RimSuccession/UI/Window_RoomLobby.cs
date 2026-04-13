using System;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using RimSuccession.Networking.DTOs;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// Lobby shown after joining a room. Displays players, room info, invite link,
    /// and (for the host) a Start Game button.
    /// </summary>
    public class Window_RoomLobby : Window
    {
        private readonly string _roomId;
        private readonly string _roomCode;
        private RoomInfoResponse _info;
        private string _status;
        private bool _loading = true;
        private float _nextRefreshTime;

        public override Vector2 InitialSize => new Vector2(720f, 560f);

        public Window_RoomLobby(string roomId, string roomCode)
        {
            _roomId = roomId;
            _roomCode = roomCode;
            doCloseX = true;
            draggable = true;
            _ = RefreshAsync();
        }

        public override void DoWindowContents(Rect inRect)
        {
            // Auto-refresh every 5 seconds.
            if (Time.time >= _nextRefreshTime && !_loading)
            {
                _nextRefreshTime = Time.time + 5f;
                _ = RefreshAsync();
            }

            var listing = new Listing_Standard();
            listing.Begin(inRect);

            Text.Font = GameFont.Medium;
            listing.Label(_info?.Room?.Name ?? "Room");
            Text.Font = GameFont.Small;

            listing.Label($"Room code: {_roomCode}  (share this with other players)");
            listing.Label($"Server: {RimSuccessionMod.Instance.Settings.ServerUrl}");

            var settings = RimSuccessionMod.Instance.Settings;
            string magicLink = $"{settings.ServerUrl.TrimEnd('/')}/join/{_roomCode}";
            if (listing.ButtonText("Copy magic link"))
            {
                GUIUtility.systemCopyBuffer = magicLink;
                Messages.Message("Magic link copied to clipboard.", MessageTypeDefOf.NeutralEvent);
            }

            listing.GapLine();

            // Players list.
            Text.Font = GameFont.Medium;
            listing.Label("Players");
            Text.Font = GameFont.Small;

            if (_info?.Players != null)
            {
                foreach (var p in _info.Players)
                {
                    bool online = _info.Online != null && _info.Online.Contains(p.Id);
                    string status = online ? "<color=#00ff00>online</color>" : "<color=#808080>offline</color>";
                    string host = p.IsHost ? " (host)" : "";
                    listing.Label($"  {p.TurnOrder + 1}. {p.Name}{host}  [{status}]");
                }
            }

            listing.GapLine();

            // Game state / actions.
            bool iAmHost = IAmHost();
            string roomState = _info?.Room?.State ?? "waiting";

            if (roomState == "waiting")
            {
                if (iAmHost)
                {
                    if (listing.ButtonText("Start Game"))
                    {
                        _ = StartGameAsync();
                    }
                    listing.Label("As host, start the game once all players have joined.");
                }
                else
                {
                    listing.Label("Waiting for host to start the game...");
                }
            }
            else if (roomState == "active")
            {
                var turn = _info?.CurrentTurn;
                if (turn != null)
                {
                    string turnPlayer = GetPlayerName(turn.PlayerId);
                    listing.Label($"Turn {turn.TurnNumber}: {turnPlayer} ({turn.State})");

                    bool isMyTurn = turn.PlayerId == ConnectionManager.Instance.PlayerId;
                    if (isMyTurn)
                    {
                        if (turn.State == "pending")
                        {
                            if (listing.ButtonText("Start my turn (download save)"))
                            {
                                Messages.Message("Turn flow not yet wired to game loader.",
                                    MessageTypeDefOf.RejectInput);
                            }
                        }
                        else if (turn.State == "active")
                        {
                            listing.Label("Your turn is in progress. Return to the game to continue.");
                        }
                    }
                    else
                    {
                        listing.Label($"Waiting for {turnPlayer} to complete their turn.");
                    }
                }
            }

            listing.GapLine();

            if (iAmHost && listing.ButtonText("Delete room"))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "Really delete this room? All saves will be lost.",
                    () => _ = DeleteRoomAsync()));
            }

            if (listing.ButtonText("Leave (keep room)"))
            {
                _ = ConnectionManager.Instance.DisconnectAsync();
                Close();
            }

            if (!string.IsNullOrEmpty(_status))
            {
                GUI.color = Color.yellow;
                listing.Label(_status);
                GUI.color = Color.white;
            }

            listing.End();
        }

        private bool IAmHost()
        {
            if (_info?.Players == null) return false;
            var myId = ConnectionManager.Instance.PlayerId;
            foreach (var p in _info.Players)
            {
                if (p.Id == myId) return p.IsHost;
            }
            return false;
        }

        private string GetPlayerName(string playerId)
        {
            if (_info?.Players == null) return playerId;
            foreach (var p in _info.Players)
            {
                if (p.Id == playerId) return p.Name;
            }
            return playerId;
        }

        private async Task RefreshAsync()
        {
            try
            {
                var info = await ConnectionManager.Instance.Api.GetRoomAsync(_roomId);
                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    _info = info;
                    _loading = false;
                });
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    _status = "Refresh failed: " + ex.Message;
                    _loading = false;
                });
            }
        }

        private async Task StartGameAsync()
        {
            try
            {
                await ConnectionManager.Instance.Api.StartGameAsync(_roomId);
                ConnectionManager.Instance.EnqueueMainThread(() => _ = RefreshAsync());
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() => _status = "Failed to start: " + ex.Message);
            }
        }

        private async Task DeleteRoomAsync()
        {
            try
            {
                await ConnectionManager.Instance.Api.DeleteRoomAsync(_roomId);
                await ConnectionManager.Instance.DisconnectAsync();
                ConnectionManager.Instance.EnqueueMainThread(() => Close());
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() => _status = "Delete failed: " + ex.Message);
            }
        }
    }
}
