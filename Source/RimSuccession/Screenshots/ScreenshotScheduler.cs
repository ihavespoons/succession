using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using Verse;

namespace RimSuccession.Screenshots
{
    /// <summary>
    /// Triggers periodic screenshot captures based on game tick intervals.
    /// Ticked by SuccessionGameComponent on the main thread (required for camera render).
    /// </summary>
    public class ScreenshotScheduler
    {
        private int _lastCaptureTick;

        public ScreenshotScheduler()
        {
            _lastCaptureTick = GenTicks.TicksGame;
        }

        public void Tick()
        {
            var settings = RimSuccessionMod.Instance?.Settings;
            if (settings == null || !settings.ScreenshotsEnabled) return;

            int interval = settings.ScreenshotIntervalTicks;
            if (interval <= 0) return;
            if (GenTicks.TicksGame - _lastCaptureTick < interval) return;

            var comp = SuccessionGameComponent.Active;
            if (comp?.TurnTracker == null || string.IsNullOrEmpty(comp.TurnTracker.RoomId)) return;
            if (!comp.TurnTracker.IsPlaying) return;

            _lastCaptureTick = GenTicks.TicksGame;

            // Capture on main thread now.
            byte[] png = ScreenshotCapture.CaptureCurrentView(settings.ScreenshotResolution);
            if (png == null) return;

            string roomId = comp.TurnTracker.RoomId;
            string turnId = comp.TurnTracker.TurnId;

            // Upload in background.
            _ = Task.Run(async () =>
            {
                try
                {
                    await ConnectionManager.Instance.Api.UploadScreenshotAsync(roomId, png, turnId);
                }
                catch (System.Exception ex)
                {
                    Log.Warning($"[{Constants.ModName}] Screenshot upload failed: {ex.Message}");
                }
            });
        }
    }
}
