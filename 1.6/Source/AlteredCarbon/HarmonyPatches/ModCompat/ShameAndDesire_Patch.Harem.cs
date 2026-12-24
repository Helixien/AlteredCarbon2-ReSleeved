using System;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        private static bool HaremLoaded() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && ShameAndDesireMemory.HasHarem;

        private static bool Visiting(Pawn pawn) => pawn != null && pawn.HasRemoteStack(out var remote)
            && remote.Needlecasted && Returning?.pawn != pawn;

        [HarmonyPatch]
        public static class HaremOffice
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(typeof(NeuralData), "CanClaimSingleRole");

            public static void Postfix(NeuralData __instance, ref bool __result)
            {
                if (!__result || NeuralData.overwriting is not { } pawn
                    || !AlteredCarbonManager.Instance.suppressBodyChangeRegistration && !editing && !Excluded(pawn)
                        && StoredEntry(__instance)?.duplicate != true && ShameAndDesireMemory.Eligible(pawn))
                    return;
                var role = ShameAndDesireMemory.Get<object>(__instance, "precept_RoleSingle");
                if (role != null && ShameAndDesireMemory.Get<object>(role, "def") is { } def
                    && ShameAndDesireMemory.Get<bool>(def, "leaderRole") && ShameAndDesireMemory.HaremIdeology(role))
                    __result = false;
            }
        }

        [HarmonyPatch]
        public static class HaremLeader
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Property(ShameAndDesireMemory.SD("HaremHead"), "Head").GetGetMethod();
            public static void Postfix(ref Pawn __result)
            {
                if (Excluded(__result) || Visiting(__result))
                    __result = null;
            }
        }

        [HarmonyPatch]
        public static class HaremSuccession
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHead"), "SetHead");

            public static void Prefix(object __instance, Pawn __0, out bool __state)
            {
                __state = __0 != null && __0 != ShameAndDesireMemory.Get<Pawn>(__instance, "head") && !editing
                    && NeuralData.overwriting == null && !Excluded(__0) && !Visiting(__0);
                if (__state && __0.HasNeuralStack(out var stack) && InstalledEntry(stack) is { duplicate: false } entry
                    && entry.memories is ShameAndDesireMemory memory)
                    memory.ResumeOffice(__0);
            }

            public static void Postfix(Pawn __0, bool __state)
            {
                if (__state && __0 == ShameAndDesireMemory.RecognizedHead())
                    ShameAndDesireMemory.Successor(__0);
            }
        }

        [HarmonyPatch]
        public static class HaremDevotion
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremBond"), "Check");
            public static bool Prefix(object __0)
            {
                if (__0 == null || editing)
                    return false;
                var pawn = ShameAndDesireMemory.Get<Pawn>(__0, "pawn");
                return pawn != null && pawn != NeuralData.overwriting && !Excluded(pawn) && !Visiting(pawn)
                    && !(pawn.HasNeuralStack(out var stack) && InstalledEntry(stack) is { duplicate: false } entry
                        && entry.memories is ShameAndDesireMemory { WaitingForCourt: true });
            }
        }

        [HarmonyPatch]
        public static class HaremMembership
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremClaim"), "Joined");
            public static bool Prefix(Pawn __0, Pawn __1) => !editing && !Excluded(__0) && !Excluded(__1)
                && !Visiting(__0) && !Visiting(__1) && (NeuralData.overwriting == null
                    || __0 != NeuralData.overwriting && __1 != NeuralData.overwriting);
        }

        [HarmonyPatch]
        public static class HaremWeddingDecision
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremWedding"), "Decide");

            public static bool Prefix(Pawn __0, Pawn __1, Pawn __2)
            {
                if (editing || synthetic)
                    return false;
                if (__0 != null && __0 == ShameAndDesireMemory.RecognizedHead() && __0 != __1 && __0 != __2 && __1 != __2
                    && !Visiting(__1) && !Visiting(__2) && ShameAndDesireMemory.Eligible(__1) && ShameAndDesireMemory.Eligible(__2)
                    && ShameAndDesireMemory.ValidCourtWedding(__1, __2))
                    return true;
                ShameAndDesireMemory.EndCourtWedding(__1, __2);
                return false;
            }
        }

        [HarmonyPatch]
        public static class HaremRitual
        {
            public static bool Prepare() => HaremLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremSacredAct"), "Done");
            public static void Postfix(object __0, ref bool __result)
            {
                if (__result && (editing || synthetic || !ShameAndDesireMemory.ValidCourtRitual(__0)))
                    __result = false;
            }
        }
    }
}
