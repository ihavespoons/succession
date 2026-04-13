using HarmonyLib;
using RimSuccession.Events;
using RimWorld;
using Verse;

namespace RimSuccession.Patches
{
    /// <summary>
    /// Captures all incident executions (raids, traders, infestations, weather, etc.).
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    public static class Patch_IncidentWorker
    {
        public static void Postfix(IncidentWorker __instance, IncidentParms parms, bool __result)
        {
            if (!__result) return;
            try { EventCapture.ReportIncident(parms, __instance.def?.defName ?? "unknown"); }
            catch { /* never crash the game over reporting */ }
        }
    }

    /// <summary>
    /// Captures pawn deaths, with emphasis on colonists.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_PawnDeath
    {
        public static void Postfix(Pawn __instance, DamageInfo? dinfo)
        {
            try { EventCapture.ReportPawnKilled(__instance, dinfo); }
            catch { }
        }
    }

    /// <summary>
    /// Captures research project completion.
    /// </summary>
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class Patch_ResearchComplete
    {
        public static void Postfix(ResearchProjectDef proj)
        {
            try { EventCapture.ReportResearch(proj); }
            catch { }
        }
    }

    /// <summary>
    /// Catch-all for notable game events: every major notification goes through LetterStack.
    /// Complements the more specific patches above.
    /// </summary>
    [HarmonyPatch(typeof(LetterStack), nameof(LetterStack.ReceiveLetter), typeof(Letter), typeof(string))]
    public static class Patch_LetterStack
    {
        public static void Postfix(Letter let)
        {
            try { EventCapture.ReportLetter(let); }
            catch { }
        }
    }
}
