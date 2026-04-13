using System.Collections.Generic;
using HarmonyLib;
using RimSuccession.Core;
using RimSuccession.UI;
using RimWorld;
using Verse;

namespace RimSuccession.Patches
{
    [HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.DoMainMenuControls))]
    public static class Patch_MainMenu
    {
        public static void Prefix(ref List<ListableOption> optList)
        {
            var option = new ListableOption(Constants.ModName, OnClick);

            // Insert after "Options" or at the end.
            // We put it near the top so it's discoverable.
            int insertIndex = optList.FindIndex(o => o.label == "Options".Translate());
            if (insertIndex < 0)
            {
                optList.Add(option);
            }
            else
            {
                optList.Insert(insertIndex, option);
            }
        }

        private static void OnClick()
        {
            var settings = RimSuccessionMod.Instance?.Settings;
            if (settings == null) return;

            if (string.IsNullOrEmpty(settings.PlayerName))
            {
                Find.WindowStack.Add(new Window_Login());
            }
            else
            {
                Find.WindowStack.Add(new Window_RoomBrowser());
            }
        }
    }
}
