using UnityEngine;
using Verse;

namespace RimSuccession.Core
{
    public class RimSuccessionMod : Mod
    {
        public static RimSuccessionMod Instance { get; private set; }
        public RimSuccessionSettings Settings { get; }

        public RimSuccessionMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<RimSuccessionSettings>();
            Log.Message($"[{Constants.ModName}] Mod instantiated.");
        }

        public override string SettingsCategory() => Constants.ModName;

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Settings.DoSettingsWindow(inRect);
            base.DoSettingsWindowContents(inRect);
        }
    }
}
