using System;
using RimSuccession.Core;
using UnityEngine;
using Verse;

namespace RimSuccession.Turns
{
    public enum TurnPhase
    {
        WaitingForSave,   // save not yet received from previous player
        Playing,          // active turn in progress
        Ending,           // player or timer triggered end — preparing upload
        Uploading,        // save is being uploaded
        Observing         // someone else is playing; we're spectating
    }

    /// <summary>
    /// Monitors in-game tick progression during a succession turn and fires turn-end events
    /// when the configured duration elapses. State lives on the GameComponent so it's saved with the game.
    /// </summary>
    public class TurnTracker : IExposable
    {
        public string RoomId;
        public string TurnId;
        public int TurnNumber;
        public string ActivePlayerId;
        public int TurnStartTick = -1;
        public int TurnDurationTicks = Constants.TicksPerQuadrum;
        public TurnPhase Phase = TurnPhase.Observing;

        public event Action TurnTimeExpired;

        public int TicksRemaining
        {
            get
            {
                if (TurnStartTick < 0) return TurnDurationTicks;
                return TurnStartTick + TurnDurationTicks - GenTicks.TicksGame;
            }
        }

        public float DaysRemaining => Mathf.Max(0f, (float)TicksRemaining / Constants.TicksPerDay);

        public bool IsPlaying => Phase == TurnPhase.Playing;

        public void StartTurn(string turnId, string playerId, int turnNumber, int durationTicks)
        {
            TurnId = turnId;
            ActivePlayerId = playerId;
            TurnNumber = turnNumber;
            TurnDurationTicks = durationTicks;
            TurnStartTick = GenTicks.TicksGame;
            Phase = TurnPhase.Playing;
        }

        public void SetObserving()
        {
            Phase = TurnPhase.Observing;
        }

        public void BeginEnding()
        {
            if (Phase == TurnPhase.Playing) Phase = TurnPhase.Ending;
        }

        public void BeginUploading()
        {
            Phase = TurnPhase.Uploading;
        }

        public void Tick()
        {
            if (Phase != TurnPhase.Playing) return;
            if (TurnStartTick < 0) return;
            if (TicksRemaining <= 0)
            {
                Phase = TurnPhase.Ending;
                TurnTimeExpired?.Invoke();
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref RoomId, "roomId");
            Scribe_Values.Look(ref TurnId, "turnId");
            Scribe_Values.Look(ref TurnNumber, "turnNumber");
            Scribe_Values.Look(ref ActivePlayerId, "activePlayerId");
            Scribe_Values.Look(ref TurnStartTick, "turnStartTick", -1);
            Scribe_Values.Look(ref TurnDurationTicks, "turnDurationTicks", Constants.TicksPerQuadrum);
            Scribe_Values.Look(ref Phase, "phase", TurnPhase.Observing);
        }
    }

}
