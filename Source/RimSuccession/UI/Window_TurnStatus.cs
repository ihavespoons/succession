using RimSuccession.Core;
using RimSuccession.Turns;
using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// In-game HUD overlay showing current turn, player, and remaining time.
    /// Non-modal, draggable, persistent while a game is loaded.
    /// </summary>
    public class Window_TurnStatus : Window
    {
        public override Vector2 InitialSize => new Vector2(260f, 110f);

        protected override float Margin => 6f;

        public Window_TurnStatus()
        {
            doCloseX = false;
            draggable = true;
            closeOnClickedOutside = false;
            preventCameraMotion = false;
            drawShadow = false;
            layer = WindowLayer.GameUI;
        }

        protected override void SetInitialSizeAndPosition()
        {
            windowRect = new Rect(Verse.UI.screenWidth - InitialSize.x - 10f, 10f, InitialSize.x, InitialSize.y);
        }

        public override void DoWindowContents(Rect inRect)
        {
            var comp = SuccessionGameComponent.Active;
            if (comp == null || comp.TurnTracker == null || string.IsNullOrEmpty(comp.TurnTracker.RoomId))
            {
                GUI.color = Color.gray;
                Widgets.Label(inRect, "No succession game");
                GUI.color = Color.white;
                return;
            }

            var tracker = comp.TurnTracker;

            var listing = new Listing_Standard { maxOneColumn = true };
            listing.Begin(inRect);

            Text.Font = GameFont.Small;
            listing.Label($"Turn {tracker.TurnNumber} — {tracker.Phase}");

            if (tracker.IsPlaying)
            {
                float days = tracker.DaysRemaining;
                GUI.color = days < 1f ? Color.red : (days < 3f ? Color.yellow : Color.white);
                listing.Label($"Time left: {days:F1} days");
                GUI.color = Color.white;

                var barRect = listing.GetRect(16f);
                float progress = 1f - (float)tracker.TicksRemaining / tracker.TurnDurationTicks;
                Widgets.FillableBar(barRect, Mathf.Clamp01(progress));
            }
            else if (tracker.Phase == TurnPhase.Observing)
            {
                listing.Label("Watching someone else's turn");
            }
            else if (tracker.Phase == TurnPhase.Uploading)
            {
                listing.Label("Uploading save...");
            }

            if (tracker.IsPlaying && listing.ButtonText("End turn"))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "End your turn now? The game will save and upload.",
                    () => TurnTransitionController.EndMyTurn()));
            }

            listing.End();
        }
    }
}
