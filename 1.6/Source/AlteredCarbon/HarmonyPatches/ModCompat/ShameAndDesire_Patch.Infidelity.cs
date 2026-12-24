using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        [ThreadStatic] private static NeuralData rebuilding;

        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.OverwritePawn))]
        public static class InfidelityTransfer
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && ShameAndDesireMemory.HasInfidelity;

            public static void Prefix(NeuralData __instance, out NeuralData __state)
            {
                __state = rebuilding;
                rebuilding = __instance;
            }

            public static void Finalizer(NeuralData __state) => rebuilding = __state;
        }

        [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
        public static class InfidelityDeath
        {
            public static bool Prepare() => InfidelityTransfer.Prepare();

            public static void Prefix(Pawn __instance, out Pawn __state)
            {
                __state = null;
                if (editing || __instance.Dead || Excluded(__instance))
                    return;
                if (__instance.HasNeuralStack(out var stack))
                    __state = stack.needleCastingInto?.pawn ?? __instance;
                else if (__instance.HasRemoteStack(out var remote) && remote.Needlecasted)
                    __state = __instance;
            }

            public static void Postfix(Pawn __instance, Pawn __state)
            {
                if (__state == null || !__instance.Dead)
                    return;
                try
                {
                    ShameAndDesireMemory.InterruptPacts(__state.thingIDNumber);
                }
                catch (Exception ex)
                {
                    Log.WarningOnce("[Altered Carbon] Could not interrupt Shame & Desire pacts: " + ex, 5402173);
                }
            }
        }

        [HarmonyPatch]
        public static class InfidelityRelationships
        {
            public static bool Prepare() => InfidelityTransfer.Prepare() && ShameAndDesireMemory.SD("InfidelityTogether") != null;

            public static IEnumerable<MethodBase> TargetMethods()
            {
                var type = ShameAndDesireMemory.SD("InfidelityTogether");
                yield return AccessTools.Method(type, "Began");
                yield return AccessTools.Method(type, "Ended");
            }

            public static bool Prefix(Pawn __0, Pawn __1)
            {
                if (editing || Excluded(__0) || Excluded(__1))
                    return false;
                var target = NeuralData.overwriting;
                return rebuilding == null || target == null || __0 != target && __1 != target
                    && __0?.thingIDNumber != rebuilding.PawnID && __1?.thingIDNumber != rebuilding.PawnID;
            }
        }
    }
}
