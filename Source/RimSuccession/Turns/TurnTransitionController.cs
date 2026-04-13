using System;
using System.IO;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using RimSuccession.SaveFiles;
using RimSuccession.UI;
using RimWorld;
using Verse;
using Verse.Profile;

namespace RimSuccession.Turns
{
    /// <summary>
    /// Orchestrates the end-of-turn and start-of-turn flows. Runs on the Unity main thread
    /// for the RimWorld API calls, but delegates network I/O to background tasks via ConnectionManager.
    /// </summary>
    public static class TurnTransitionController
    {
        /// <summary>
        /// Main-thread entry point: end my current turn.
        /// Pauses the game, saves to disk, uploads to the server, advances state.
        /// </summary>
        public static void EndMyTurn()
        {
            var comp = SuccessionGameComponent.Active;
            if (comp == null)
            {
                Messages.Message("No active succession game.", MessageTypeDefOf.RejectInput);
                return;
            }

            var tracker = comp.TurnTracker;
            if (string.IsNullOrEmpty(tracker.TurnId))
            {
                Messages.Message("No turn is currently active.", MessageTypeDefOf.RejectInput);
                return;
            }

            Find.TickManager.Pause();
            tracker.BeginEnding();

            string saveName = SaveFileHandler.SuccessionSaveName(tracker.TurnNumber);

            // Save the game synchronously on the main thread.
            GameDataSaveLoader.SaveGame(saveName);

            // Show transfer progress window.
            var progressWindow = new Window_SaveTransfer("Uploading save...");
            Find.WindowStack.Add(progressWindow);

            tracker.BeginUploading();
            var roomId = tracker.RoomId;
            var turnNumber = tracker.TurnNumber;

            _ = Task.Run(async () =>
            {
                try
                {
                    var data = SaveFileHandler.ReadSaveFile(saveName);
                    progressWindow.SetTotal(data.Length);

                    var (size, hash) = await SaveFileHandler.UploadAsync(roomId, turnNumber, data);

                    ConnectionManager.Instance.EnqueueMainThread(() =>
                    {
                        progressWindow.MarkComplete();
                        tracker.SetObserving();
                        Messages.Message($"Turn {turnNumber} uploaded ({size} bytes).", MessageTypeDefOf.PositiveEvent);
                    });
                }
                catch (Exception ex)
                {
                    ConnectionManager.Instance.EnqueueMainThread(() =>
                    {
                        progressWindow.SetError(ex.Message);
                        Log.Error($"[{Constants.ModName}] Upload failed: {ex}");
                    });
                }
            });
        }

        /// <summary>
        /// Download a save for the pending turn and load it into the game.
        /// </summary>
        public static async Task StartMyTurnAsync(string roomId, string turnId, int turnNumber, int durationTicks)
        {
            Window_SaveTransfer progressWindow = null;
            ConnectionManager.Instance.EnqueueMainThread(() =>
            {
                progressWindow = new Window_SaveTransfer("Downloading save...");
                Find.WindowStack.Add(progressWindow);
            });

            try
            {
                var data = await SaveFileHandler.DownloadAsync(roomId, turnId);

                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    try
                    {
                        progressWindow?.MarkComplete();

                        // Validate mods.
                        var validation = SaveFileValidator.Validate(data);
                        if (!validation.IsCompatible)
                        {
                            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                                "Save validation warning:\n\n" + validation.Summary() + "\n\nLoad anyway?",
                                () => LoadSaveAndStartTurn(data, turnId, roomId, turnNumber, durationTicks)));
                        }
                        else
                        {
                            LoadSaveAndStartTurn(data, turnId, roomId, turnNumber, durationTicks);
                        }
                    }
                    catch (Exception ex)
                    {
                        progressWindow?.SetError(ex.Message);
                        Log.Error($"[{Constants.ModName}] Start turn error: {ex}");
                    }
                });
            }
            catch (Exception ex)
            {
                ConnectionManager.Instance.EnqueueMainThread(() =>
                {
                    progressWindow?.SetError(ex.Message);
                    Log.Error($"[{Constants.ModName}] Download failed: {ex}");
                });
            }
        }

        private static void LoadSaveAndStartTurn(byte[] data, string turnId, string roomId, int turnNumber, int durationTicks)
        {
            string saveName = SaveFileHandler.SuccessionSaveName(turnNumber);
            SaveFileHandler.WriteSaveFile(saveName, data);

            // Tell the server we've started.
            _ = ConnectionManager.Instance.Api.StartTurnAsync(roomId);

            // Trigger load (RimWorld will replace the current game).
            SavedGameLoaderNow.LoadGameFromSaveFileNow(saveName);

            // After load, FinalizeInit will run. We set the turn tracker state now so that
            // it's applied once the new Game instance exists.
            // The server broadcast message handler will call tracker.StartTurn().
            var comp = SuccessionGameComponent.Active;
            if (comp != null)
            {
                comp.TurnTracker.StartTurn(turnId, ConnectionManager.Instance.PlayerId, turnNumber, durationTicks);
            }
        }
    }
}
