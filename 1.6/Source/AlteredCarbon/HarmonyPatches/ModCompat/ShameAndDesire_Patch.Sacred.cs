using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        private static bool SacredLoaded() => HaremLoaded() && ShameAndDesireMemory.SD("SacredPregnancy") != null
            && ShameAndDesireMemory.SD("Pregnancies")?.GetMethod("Born", BindingFlags.NonPublic | BindingFlags.Static) != null;

        private static void SacredFailure(Exception error) =>
            Log.WarningOnce("[Altered Carbon] Could not reconcile a sacred birth: " + error, 5402188);

        [HarmonyPatch]
        public static class SacredData
        {
            public static bool Prepare() => SacredLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHead"), "ExposeData");
            public static void Prefix(object __instance)
            {
                if (Scribe.mode != LoadSaveMode.Saving)
                    return;
                try { ShameAndDesireMemory.PreserveSacred(__instance); }
                catch (Exception ex) { SacredFailure(ex); }
            }
            public static void Postfix(object __instance) => ShameAndDesireMemory.ExposeSacred(__instance);
        }

        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.OverwritePawn))]
        public static class SacredTransfer
        {
            public static bool Prepare() => ParentTracking();

            public static void Prefix(NeuralData __instance, Pawn pawn, bool changeGlobalData, out int __state)
            {
                __state = -1;
                if (editing || synthetic || pawn == null || pawn.Dead || __instance.IsDummyPawn(pawn)
                    || !changeGlobalData && !(pawn.HasNeuralStack(out var stack) && stack.Needlecasting))
                    return;
                try
                {
                    int source = ShameAndDesireMemory.SacredSource(__instance, StoredEntry(__instance));
                    if (SacredLoaded())
                        ShameAndDesireMemory.PreserveSacred();
                    if (changeGlobalData && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                        __state = source;
                }
                catch (Exception ex) { SacredFailure(ex); }
            }

            public static void Postfix(NeuralData __instance, Pawn pawn, int __state)
            {
                if (__state < 0)
                    return;
                try
                {
                    ShameAndDesireMemory.MoveParents(__instance, __state, pawn);
                    ShameAndDesireMemory.RetrySacred(pawn);
                }
                catch (Exception ex) { SacredFailure(ex); }
            }
        }

        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.EndNeedlecasting))]
        public static class SacredReturn
        {
            public static bool Prepare() => SacredLoaded();
            public static void Prefix(Hediff_RemoteStack __instance, out Pawn __state) =>
                __state = (__instance.Source as Hediff_NeuralStack)?.pawn;

            public static void Postfix(Hediff_RemoteStack __instance, Pawn __state)
            {
                try
                {
                    ShameAndDesireMemory.RetrySacred(__state);
                    ShameAndDesireMemory.RetrySacred(__instance.pawn);
                }
                catch (Exception ex) { SacredFailure(ex); }
            }
        }

        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.CreateEmptySleeve))]
        public static class SacredSleeve
        {
            public static bool Prepare() => SacredLoaded();
            public static void Prefix(Pawn pawn)
            {
                if (building || synthetic || pawn == null || pawn.IsDummyPawn())
                    return;
                try { ShameAndDesireMemory.PreserveSacred(); }
                catch (Exception ex) { SacredFailure(ex); }
            }
        }

        [HarmonyPatch]
        public static class SacredCheck
        {
            public static bool Prepare() => SacredLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHeirs"), "CheckSacredBirths");

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
                instructions.MethodReplacer(ShameAndDesireMemory.SD("Pregnancies").GetMethod("Children"),
                    AccessTools.Method(typeof(ShameAndDesireMemory), nameof(ShameAndDesireMemory.SacredChildren)));

            public static void Prefix(object __0)
            {
                try { ShameAndDesireMemory.RecoverSacred(__0); }
                catch (Exception ex) { SacredFailure(ex); }
            }

            public static void Postfix(object __0)
            {
                try { ShameAndDesireMemory.FinishSacred(__0); }
                catch (Exception ex) { SacredFailure(ex); }
            }
        }

        [HarmonyPatch]
        public static class SacredMark
        {
            public static bool Prepare() => SacredLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHeirs"), "MarkSacred");
            public static void Prefix(Pawn __0, ref Pawn __1, ref Pawn __2)
            {
                try { ShameAndDesireMemory.SacredParents(__0, ref __1, ref __2); }
                catch (Exception ex) { SacredFailure(ex); }
            }
        }

        [HarmonyPatch]
        public static class SacredMemory
        {
            public static bool Prepare() => SacredLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHeirs"), "Rejoice");
            public static bool Prefix(Pawn __0) => __0 != null && !Excluded(__0) && !Visiting(__0)
                && !(__0.HasNeuralStack(out var stack) && stack.Needlecasting);
        }

        [HarmonyPatch]
        public static class SacredNotice
        {
            public static bool Prepare() => SacredLoaded();
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("HaremHeirs"), "ParentsSee");
            public static bool Prefix(Pawn __0)
            {
                try { return ShameAndDesireMemory.SacredSighting(__0); }
                catch (Exception ex) { SacredFailure(ex); return false; }
            }
        }
    }
}
