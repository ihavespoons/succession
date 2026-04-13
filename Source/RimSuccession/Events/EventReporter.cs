using System.Collections.Generic;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using RimSuccession.Networking.DTOs;
using Verse;

namespace RimSuccession.Events
{
    /// <summary>
    /// Buffers captured events and ships them to the server in batches.
    /// Drained via SuccessionGameComponent.GameComponentTick.
    /// </summary>
    public class EventReporter
    {
        private readonly List<CapturedEvent> _buffer = new List<CapturedEvent>();
        private int _lastFlushTick;

        public EventReporter()
        {
            EventCapture.OnEvent += OnEvent;
            _lastFlushTick = GenTicks.TicksGame;
        }

        ~EventReporter()
        {
            EventCapture.OnEvent -= OnEvent;
        }

        private void OnEvent(CapturedEvent evt)
        {
            lock (_buffer)
            {
                _buffer.Add(evt);
                if (_buffer.Count >= Constants.EventBufferMaxSize)
                {
                    Flush();
                }
            }
        }

        public void Tick()
        {
            var settings = RimSuccessionMod.Instance?.Settings;
            if (settings == null || !settings.EventReportingEnabled) return;

            if (GenTicks.TicksGame - _lastFlushTick >= Constants.EventFlushIntervalTicks)
            {
                lock (_buffer) { Flush(); }
            }
        }

        private void Flush()
        {
            if (_buffer.Count == 0) return;

            var comp = SuccessionGameComponent.Active;
            var roomId = comp?.TurnTracker?.RoomId;
            var turnId = comp?.TurnTracker?.TurnId;
            if (string.IsNullOrEmpty(roomId))
            {
                _buffer.Clear();
                return;
            }

            var events = new List<EventItem>(_buffer.Count);
            foreach (var e in _buffer)
            {
                events.Add(new EventItem { Type = e.Type, Payload = e.Payload });
            }
            _buffer.Clear();
            _lastFlushTick = GenTicks.TicksGame;

            var req = new EventsRequest { TurnId = turnId, Events = events };
            _ = Task.Run(async () =>
            {
                try
                {
                    await ConnectionManager.Instance.Api.PostEventsAsync(roomId, req);
                }
                catch (System.Exception ex)
                {
                    Log.Warning($"[{Constants.ModName}] Failed to flush events: {ex.Message}");
                }
            });
        }
    }
}
