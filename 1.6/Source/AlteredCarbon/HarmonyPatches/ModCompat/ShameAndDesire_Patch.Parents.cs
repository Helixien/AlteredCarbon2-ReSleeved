using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        private static bool ParentTracking() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"])
            && (ShameAndDesireMemory.HasHarem || ShameAndDesireMemory.HasInfidelity)
            && ShameAndDesireMemory.SD("Pregnancies")?.GetMethod("FatherOf") != null;

        private static void ParentFailure(Exception error) =>
            Log.WarningOnce("[Altered Carbon] Could not reconcile a Shame & Desire pregnancy: " + error, 5402189);

        [HarmonyPatch]
        public static class SocialParents
        {
            public static bool Prepare() => ParentTracking();

            public static IEnumerable<MethodBase> TargetMethods()
            {
                if (ShameAndDesireMemory.HasHarem)
                {
                    yield return AccessTools.Method(ShameAndDesireMemory.SD("HaremLook"), "Look");
                    yield return AccessTools.Method(ShameAndDesireMemory.SD("HaremChildren"), "Look");
                    yield return AccessTools.Method(ShameAndDesireMemory.SD("HaremHeirs"), "CarriesHeads");
                }
                if (ShameAndDesireMemory.HasInfidelity)
                {
                    yield return AccessTools.Method(ShameAndDesireMemory.SD("InfidelityCompare"), "LoversSee");
                    yield return AccessTools.Method(ShameAndDesireMemory.SD("Swaps"), "DailyCheck");
                }
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var rules = ShameAndDesireMemory.SD("Pregnancies");
                var memory = typeof(ShameAndDesireMemory);
                return instructions.MethodReplacer(rules.GetMethod("FatherOf"), AccessTools.Method(memory, nameof(ShameAndDesireMemory.SocialFather)))
                    .MethodReplacer(rules.GetMethod("By"), AccessTools.Method(memory, nameof(ShameAndDesireMemory.SocialPregnancy)))
                    .MethodReplacer(rules.GetMethod("OtherParent"), AccessTools.Method(memory, nameof(ShameAndDesireMemory.SocialOther)));
            }
        }

        [HarmonyPatch]
        public static class CourtBirth
        {
            public static bool Prepare() => HaremLoaded() && ParentTracking();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremChildren"), "Look");
            public static bool Prefix(Pawn __0, Pawn __1, List<Pawn> __2, ref bool __result)
            {
                try { return ShameAndDesireMemory.ContinueCourtLook(__0, __1, __2, ref __result); }
                catch (Exception ex) { ParentFailure(ex); return true; }
            }
        }

        [HarmonyPatch(typeof(Hediff_Pregnant), "DoBirthSpawn")]
        public static class BirthSpawn
        {
            public static bool Prepare() => ParentTracking();

            [HarmonyPriority(Priority.First)]
            public static void Prefix(Pawn __0, Pawn __1, out HashSet<int> __state)
            {
                __state = null;
                try { __state = ShameAndDesireMemory.BeforeBirth(__0, __1); }
                catch (Exception ex) { ParentFailure(ex); }
            }

            public static void Postfix(Pawn __0, Pawn __1, HashSet<int> __state)
            {
                try { ShameAndDesireMemory.AfterBirth(__0, __1, __state); }
                catch (Exception ex) { ParentFailure(ex); }
            }
        }

        [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
        public static class VanillaDelivery
        {
            public static bool Prepare() => ParentTracking();
            public static void Postfix(Thing __5, Pawn __6, Thing __result)
            {
                try { ShameAndDesireMemory.Delivered(__5 as Pawn, __6, __result as Pawn, 0); }
                catch (Exception ex) { ParentFailure(ex); }
            }
        }

        [HarmonyPatch]
        public static class RJWDelivery
        {
            private static MethodInfo target;

            public static bool Prepare() => ParentTracking() && ModLister.AnyModActiveNoSuffix(["rim.job.world"])
                && (target = AccessTools.Method(AccessTools.TypeByName("rjw.Hediff_BasePregnancy"), "PostBirth")) != null;

            public static MethodBase TargetMethod() => target;
            public static void Postfix(Hediff __instance, Pawn __0, Pawn __1, Pawn __2)
            {
                try { ShameAndDesireMemory.Delivered(__0, __1, __2, __instance.loadID); }
                catch (Exception ex) { ParentFailure(ex); }
            }
        }
    }
}
