using UnityEngine;
using Verse;

namespace RimSuccession.Core
{
    public class RimSuccessionSettings : ModSettings
    {
        public string ServerUrl = Constants.DefaultServerUrl;
        public string PlayerName = "";
        public string AuthToken = "";
        public string CurrentRoomId = "";

        public int ScreenshotIntervalTicks = Constants.DefaultScreenshotIntervalTicks;
        public int ScreenshotResolution = 1024;
        public bool ScreenshotsEnabled = true;

        public bool EventReportingEnabled = true;
        public bool ChatEnabled = true;
        public bool ShowTurnOverlay = true;
        public bool AutoSaveOnTurnEnd = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ServerUrl, "serverUrl", Constants.DefaultServerUrl);
            Scribe_Values.Look(ref PlayerName, "playerName", "");
            Scribe_Values.Look(ref AuthToken, "authToken", "");
            Scribe_Values.Look(ref CurrentRoomId, "currentRoomId", "");
            Scribe_Values.Look(ref ScreenshotIntervalTicks, "screenshotIntervalTicks", Constants.DefaultScreenshotIntervalTicks);
            Scribe_Values.Look(ref ScreenshotResolution, "screenshotResolution", 1024);
            Scribe_Values.Look(ref ScreenshotsEnabled, "screenshotsEnabled", true);
            Scribe_Values.Look(ref EventReportingEnabled, "eventReportingEnabled", true);
            Scribe_Values.Look(ref ChatEnabled, "chatEnabled", true);
            Scribe_Values.Look(ref ShowTurnOverlay, "showTurnOverlay", true);
            Scribe_Values.Look(ref AutoSaveOnTurnEnd, "autoSaveOnTurnEnd", true);
        }

        public void DoSettingsWindow(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("Server URL:");
            ServerUrl = listing.TextEntry(ServerUrl);
            listing.Gap();

            listing.Label("Display name:");
            PlayerName = listing.TextEntry(PlayerName);
            listing.Gap();

            listing.CheckboxLabeled("Show turn overlay HUD", ref ShowTurnOverlay);
            listing.CheckboxLabeled("Enable chat", ref ChatEnabled);
            listing.CheckboxLabeled("Report game events to server", ref EventReportingEnabled);
            listing.CheckboxLabeled("Upload screenshots", ref ScreenshotsEnabled);
            listing.CheckboxLabeled("Auto-save on turn end", ref AutoSaveOnTurnEnd);
            listing.Gap();

            listing.Label($"Screenshot interval: {ScreenshotIntervalTicks / Constants.TicksPerDay} day(s)");
            ScreenshotIntervalTicks = (int)listing.Slider(ScreenshotIntervalTicks, Constants.TicksPerHour, Constants.TicksPerDay * 15);

            listing.Label($"Screenshot resolution: {ScreenshotResolution}px");
            ScreenshotResolution = (int)listing.Slider(ScreenshotResolution, 512, 4096);

            listing.End();
        }
    }
}
