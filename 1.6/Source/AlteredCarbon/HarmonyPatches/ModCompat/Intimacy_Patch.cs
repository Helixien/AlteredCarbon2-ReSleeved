using System.Linq;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    [HarmonyPatch]
    public static class Intimacy_Patch
    {
        public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["LovelyDovey.Sex.WithEuterpe"]);

        private static IntimacyCompatibilityEntry Entry(NeuralData data)
        {
            return data.ModCompatibilityEntries.OfType<IntimacyCompatibilityEntry>().FirstOrDefault();
        }

        private static void Capture(NeuralData data, Pawn pawn)
        {
            var entry = Entry(data);
            if (entry == null)
                return;

            entry.FetchData(pawn);
            IntimacyRejections.Capture(entry, pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyFromPawn))]
        private static void CaptureRejections(NeuralData __instance, Pawn pawn)
        {
            if (pawn.Dead || pawn.IsDummyPawn() || pawn.IsEmptySleeve())
                return;

            if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted
                && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return;

            if (Entry(__instance) is { } entry)
                IntimacyRejections.Capture(entry, pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void RestoreRejections(NeuralData __instance, Pawn pawn)
        {
            if (pawn.Dead || __instance.IsDummyPawn(pawn) || (__instance.host?.Destroyed == true && pawn.ParentHolder == null))
                return;

            if (__instance.hostPawn == pawn && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return;

            if (Entry(__instance) is { } entry)
                IntimacyRejections.Restore(entry, __instance, pawn);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.EndNeedlecasting))]
        private static void RememberNeedlecastMinds(Hediff_RemoteStack __instance,
            out (Hediff_NeuralStack caster, NeuralData original) __state)
        {
            __state = (__instance.sourceHediff, __instance.originalPawnData);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.EndNeedlecasting))]
        private static void RestoreNeedlecastCooldowns(Hediff_RemoteStack __instance,
            (Hediff_NeuralStack caster, NeuralData original) __state)
        {
            if (__state.caster != null)
                Entry(__state.caster.NeuralData)?.RestoreCooldown(__state.caster.pawn);
            if (__state.original != null && !__instance.pawn.IsEmptySleeve())
                Entry(__state.original)?.RestoreCooldown(__instance.pawn);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
        private static void CaptureBeforeDeath(Pawn __instance)
        {
            if (__instance.Dead || __instance.IsEmptySleeve() || __instance.IsDummyPawn())
                return;

            if (__instance.HasNeuralStack(out var stack))
            {
                Capture(stack.NeuralData, stack.needleCastingInto?.pawn ?? __instance);
            }
            else if (__instance.HasRemoteStack(out var remote) && remote.Needlecasted)
            {
                Capture(remote.Source.NeuralData, __instance);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_NeuralStack), nameof(Hediff_NeuralStack.PostRemoved))]
        private static void CaptureBeforeRemoval(Hediff_NeuralStack __instance)
        {
            if (__instance.def == AC_DefOf.AC_ArchotechStack && !__instance.preventSpawningStack
                && !__instance.preventKill && !__instance.pawn.Dead)
            {
                Capture(__instance.NeuralData, __instance.needleCastingInto?.pawn ?? __instance.pawn);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyOriginalData))]
        private static void RecoverStoredData(NeuralData __instance, NeuralData other)
        {
            if (__instance.hostPawn != null && Entry(other) is { } source)
            {
                Entry(__instance)?.RecoverFrom(source, __instance.hostPawn.Dead);
            }
        }
    }
}
