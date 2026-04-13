using RimSuccession.Core;
using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// Initial screen where the player sets their display name and server URL before
    /// creating or joining a room. There is no account system — the name + server is enough.
    /// </summary>
    public class Window_Login : Window
    {
        private string _playerName;
        private string _serverUrl;
        private string _error;

        public override Vector2 InitialSize => new Vector2(500f, 320f);

        public Window_Login()
        {
            var settings = RimSuccessionMod.Instance.Settings;
            _playerName = settings.PlayerName ?? "";
            _serverUrl = string.IsNullOrEmpty(settings.ServerUrl) ? Constants.DefaultServerUrl : settings.ServerUrl;

            doCloseX = true;
            closeOnClickedOutside = false;
            draggable = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            Text.Font = GameFont.Medium;
            listing.Label(Constants.ModName);
            Text.Font = GameFont.Small;
            listing.Gap();

            listing.Label("Display name");
            _playerName = listing.TextEntry(_playerName);
            listing.Gap();

            listing.Label("Server URL");
            _serverUrl = listing.TextEntry(_serverUrl);
            listing.Gap();

            if (!string.IsNullOrEmpty(_error))
            {
                GUI.color = Color.red;
                listing.Label(_error);
                GUI.color = Color.white;
            }

            listing.Gap();

            var buttonRect = listing.GetRect(40f);
            if (Widgets.ButtonText(buttonRect, "Continue"))
            {
                TrySave();
            }

            listing.End();
        }

        private void TrySave()
        {
            if (string.IsNullOrWhiteSpace(_playerName))
            {
                _error = "Display name is required.";
                return;
            }
            if (_playerName.Length > 50)
            {
                _error = "Display name is too long (max 50 chars).";
                return;
            }
            if (string.IsNullOrWhiteSpace(_serverUrl))
            {
                _error = "Server URL is required.";
                return;
            }

            var settings = RimSuccessionMod.Instance.Settings;
            settings.PlayerName = _playerName.Trim();
            settings.ServerUrl = _serverUrl.Trim();
            RimSuccessionMod.Instance.WriteSettings();

            Close();
            Find.WindowStack.Add(new Window_RoomBrowser());
        }
    }
}
