using System;
using HarmonyLib;
using Verse;

namespace AlteredCarbon
{
    [StaticConstructorOnStartup]
    internal static class LactationExpansion
    {
        internal static readonly Type ProductionType;

        static LactationExpansion()
        {
            if (!LactationExpansion_Patch.Prepare())
                return;

            Pawn_NeedsTracker_ShouldHaveNeed_Patch.bodyNeeds.Add("Chemical_Broodmother");
            ProductionType = AccessTools.TypeByName("EuterpeMilkyTitfuck.HediffComp_Lactation");
            var decayType = AccessTools.TypeByName("EuterpeMilkyTitfuck.HediffComp_LactationDecay");
            var production = AccessTools.DeclaredMethod(ProductionType, nameof(HediffComp.CompPostTickInterval));
            var decay = AccessTools.DeclaredMethod(decayType, "SeverityChangePerDay");
            var added = AccessTools.DeclaredMethod(decayType, nameof(HediffComp.CompPostPostAdd));
            var checkStasis = new HarmonyMethod(typeof(LactationExpansion), nameof(CanLactate));
            if (production != null)
                AC_Utils.harmony.Patch(production, prefix: checkStasis);
            if (decay != null)
                AC_Utils.harmony.Patch(decay, prefix: checkStasis);
            if (added != null)
                AC_Utils.harmony.Patch(added, postfix: new HarmonyMethod(typeof(LactationExpansion), nameof(RestorePermission)));
            if (production == null || decay == null || added == null)
                Log.Warning("[Altered Carbon] Some Lactation Expansion methods could not be found. Check the installed mod version.");
        }

        private static bool CanLactate(HediffComp __instance)
        {
            return !__instance.Pawn.HasHediff(AC_DefOf.AC_CryptoStasis);
        }

        private static void RestorePermission(HediffComp __instance)
        {
            var pawn = __instance.Pawn;
            LactationExpansion_Patch.CurrentEntry(pawn)?.RestorePermission(pawn);
        }
    }
}
