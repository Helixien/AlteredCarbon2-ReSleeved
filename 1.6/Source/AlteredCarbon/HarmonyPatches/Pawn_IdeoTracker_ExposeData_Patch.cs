using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    [HarmonyPatch(typeof(Pawn_IdeoTracker), "ExposeData")]
    public static class Pawn_IdeoTracker_ExposeData_Patch
    {
        public static void Prefix(Pawn_IdeoTracker __instance)
        {
            if (__instance.pawn.IsEmptySleeve())
            {
                // Empty sleeves have no ideoligion. The placeholder stops the game from assigning a fallback one after
                // loading. It must not be there when saving, since the save would then reference a missing ideoligion.
                __instance.ideo = Scribe.mode == LoadSaveMode.PostLoadInit ? new Ideo() : null;
            }
        }
        public static void Postfix(Pawn_IdeoTracker __instance)
        {
            if (__instance.pawn.IsEmptySleeve())
            {
                __instance.ideo = null;
            }
        }
    }
}

