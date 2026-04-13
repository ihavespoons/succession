using System.Reflection;
using HarmonyLib;
using RimSuccession.Core;
using Verse;

namespace RimSuccession.Patches
{
    [StaticConstructorOnStartup]
    public static class HarmonyInit
    {
        static HarmonyInit()
        {
            var harmony = new Harmony(Constants.HarmonyId);
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.Message($"[{Constants.ModName}] Harmony patches applied.");
        }
    }
}
