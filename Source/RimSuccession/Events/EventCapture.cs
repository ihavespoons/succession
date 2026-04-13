using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimSuccession.Events
{
    /// <summary>
    /// Represents a captured game event ready for batch shipment to the server.
    /// </summary>
    public class CapturedEvent
    {
        public string Type;
        public Dictionary<string, object> Payload;
        public int Tick;
    }

    /// <summary>
    /// Static entry point called from Harmony patches. Keeps patches themselves lightweight
    /// and routes all captured data to the per-game EventReporter.
    /// </summary>
    public static class EventCapture
    {
        /// <summary>
        /// Called whenever an event is captured anywhere in the mod. The EventReporter
        /// subscribes to this to buffer events for periodic flush.
        /// </summary>
        public static event Action<CapturedEvent> OnEvent;

        public static void Report(string type, Dictionary<string, object> payload)
        {
            var evt = new CapturedEvent
            {
                Type = type,
                Payload = payload ?? new Dictionary<string, object>(),
                Tick = GenTicks.TicksGame
            };
            OnEvent?.Invoke(evt);
        }

        // Convenience methods used by Harmony patches.

        public static void ReportIncident(IncidentParms parms, string defName)
        {
            Report("incident", new Dictionary<string, object>
            {
                ["def"] = defName,
                ["faction"] = parms.faction?.Name ?? "",
                ["points"] = parms.points,
            });
        }

        public static void ReportPawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            var payload = new Dictionary<string, object>
            {
                ["name"] = pawn.Name?.ToStringFull ?? pawn.LabelShort,
                ["isColonist"] = pawn.IsColonist,
                ["isSlave"] = pawn.IsSlave,
            };
            if (dinfo.HasValue)
            {
                payload["damageDef"] = dinfo.Value.Def?.defName ?? "";
                payload["instigator"] = dinfo.Value.Instigator?.LabelShort ?? "";
            }
            Report("pawn_killed", payload);
        }

        public static void ReportResearch(ResearchProjectDef project)
        {
            Report("research_complete", new Dictionary<string, object>
            {
                ["def"] = project.defName,
                ["label"] = project.LabelCap.RawText ?? "",
            });
        }

        public static void ReportLetter(Letter letter)
        {
            Report("letter", new Dictionary<string, object>
            {
                ["label"] = letter.Label.RawText ?? "",
                ["def"] = letter.def?.defName ?? "",
            });
        }
    }
}
