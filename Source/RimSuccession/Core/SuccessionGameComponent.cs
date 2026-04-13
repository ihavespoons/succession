using RimSuccession.Events;
using RimSuccession.Networking;
using RimSuccession.Screenshots;
using RimSuccession.Turns;
using Verse;

namespace RimSuccession.Core
{
    /// <summary>
    /// Central per-game runtime. Created automatically by RimWorld when a succession game is loaded.
    /// Drives turn tracking, event reporting, and screenshot scheduling.
    /// State is serialized with the save file so that turn progress survives save/load.
    /// </summary>
    public class SuccessionGameComponent : GameComponent
    {
        public TurnTracker TurnTracker = new TurnTracker();

        // These are transient — recreated each session.
        private EventReporter _eventReporter;
        private ScreenshotScheduler _screenshotScheduler;

        public static SuccessionGameComponent Active =>
            Verse.Current.Game?.GetComponent<SuccessionGameComponent>();

        public SuccessionGameComponent(Game game) : base()
        {
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            _eventReporter = new EventReporter();
            _screenshotScheduler = new ScreenshotScheduler();

            if (!string.IsNullOrEmpty(TurnTracker.RoomId))
            {
                Log.Message($"[{Constants.ModName}] Succession game loaded. Room: {TurnTracker.RoomId}, Turn: {TurnTracker.TurnNumber}");
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();

            // Pump main-thread queue from network callbacks.
            ConnectionManager.Instance.PumpMainThread();

            TurnTracker?.Tick();
            _eventReporter?.Tick();
            _screenshotScheduler?.Tick();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref TurnTracker, "turnTracker");
            if (Scribe.mode == LoadSaveMode.LoadingVars && TurnTracker == null)
            {
                TurnTracker = new TurnTracker();
            }
        }
    }
}
