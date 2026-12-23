using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    [HarmonyPatch]
    public static class ShameAndDesire_Patch
    {
        private static FieldInfo admittedPawn;

        [HarmonyPatch]
        public static class InheritedWitness
        {
            private static MethodInfo target, entryOf, isTold;

            public static bool Prepare()
            {
                if (!ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]))
                    return false;
                var knowing = AccessTools.TypeByName("ShameAndDesire.Knowing");
                var story = AccessTools.TypeByName("ShameAndDesire.EncounterStory");
                target = knowing?.GetMethod("Saw", new[] { typeof(Pawn), typeof(int) });
                entryOf = story?.GetMethod("EntryOf", new[] { typeof(Pawn), typeof(int) });
                isTold = entryOf == null ? null : story.GetMethod("IsTold", new[] { entryOf.ReturnType });
                return target?.ReturnType == typeof(bool) && isTold?.ReturnType == typeof(bool);
            }

            public static MethodBase TargetMethod() => target;

            public static void Postfix(Pawn pawn, int encounter, ref bool __result)
            {
                if (__result || encounter == 0 || pawn == null || pawn.Dead || pawn.IsEmptySleeve() || pawn.IsDummyPawn())
                    return;
                if (!pawn.HasNeuralStack(out _) && !(pawn.HasRemoteStack(out var remote) && remote.Needlecasted))
                    return;

                var story = entryOf.Invoke(null, new object[] { pawn, encounter });
                if (story != null && !(bool)isTold.Invoke(null, new[] { story }))
                    __result = true;
            }
        }

        public static bool Prepare()
        {
            if (!ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]))
                return false;

            if (admittedPawn == null)
            {
                var admitted = AccessTools.TypeByName("ShameAndDesire.SDGameComponent")?.GetEvent("PawnAdmitted");
                var field = AccessTools.TypeByName("ShameAndDesire.SDPawnData")?.GetField("pawn");
                if (admitted != null && field?.FieldType == typeof(Pawn))
                {
                    var handler = Delegate.CreateDelegate(admitted.EventHandlerType,
                        AccessTools.Method(typeof(ShameAndDesire_Patch), nameof(OnAdmitted)), false);
                    if (handler != null)
                    {
                        admitted.AddEventHandler(null, handler);
                        admittedPawn = field;
                    }
                }
            }
            return true;
        }

        private static void OnAdmitted(object data)
        {
            if (admittedPawn.GetValue(data) is Pawn pawn && pawn != NeuralData.overwriting
                && pawn.HasNeuralStack(out var stack) && !pawn.IsDummyPawn() && !pawn.IsEmptySleeve())
            {
                if (Entry(stack.NeuralData) is { Pending: true } entry)
                {
                    entry.RestoreIfPending(pawn);
                    ShameAndDesireMemory.Restore(entry, pawn);
                }
            }
        }

        private static ShameAndDesireCompatibilityEntry Entry(NeuralData data)
        {
            return data?.ModCompatibilityEntries.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
        }

        private static void Capture(NeuralData data, Pawn pawn)
        {
            var entry = Entry(data);
            entry?.FetchData(pawn);
            ShameAndDesireMemory.Capture(entry, pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyFromPawn))]
        private static void CaptureMemories(NeuralData __instance, Pawn pawn)
        {
            if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted
                && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return;
            ShameAndDesireMemory.Capture(Entry(__instance), pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyDataFrom))]
        private static void MarkDuplicate(NeuralData __instance, bool isDuplicateOperation)
        {
            if (isDuplicateOperation && Entry(__instance) is { } entry)
                entry.duplicate = true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.Needlecast))]
        private static void StopSourceInteractions(Hediff_RemoteStack __instance)
        {
            if (__instance.Source is Hediff_NeuralStack source && source.pawn != null)
                ShameAndDesireMemory.CancelInteractions(source.pawn);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.OverwritePawn))]
        private static void StopInteractions(NeuralData __instance, Pawn pawn, bool changeGlobalData)
        {
            if (!changeGlobalData || pawn.Dead || __instance.IsDummyPawn(pawn))
                return;
            if (__instance.PawnID != pawn.thingIDNumber || Recipe_InstallNeuralStack.pawnToInstallStack == pawn
                || AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                ShameAndDesireMemory.CancelInteractions(pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void RestoreMemories(NeuralData __instance, Pawn pawn)
        {
            if (!__instance.IsDummyPawn(pawn) && !(__instance.host?.Destroyed == true && pawn.ParentHolder == null))
                ShameAndDesireMemory.Restore(Entry(__instance), pawn);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
        private static void CaptureBeforeDeath(Pawn __instance)
        {
            if (__instance.Dead || __instance.IsEmptySleeve() || __instance.IsDummyPawn())
                return;

            if (__instance.HasNeuralStack(out var stack))
                Capture(stack.NeuralData, stack.needleCastingInto?.pawn ?? __instance);
            else if (__instance.HasRemoteStack(out var remote) && remote.Needlecasted)
                Capture(remote.Source.NeuralData, __instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_NeuralStack), nameof(Hediff_NeuralStack.PostRemoved))]
        private static void CaptureBeforeRemoval(Hediff_NeuralStack __instance)
        {
            if (__instance.def == AC_DefOf.AC_ArchotechStack && !__instance.preventSpawningStack
                && !__instance.preventKill && !__instance.pawn.Dead)
                Capture(__instance.NeuralData, __instance.needleCastingInto?.pawn ?? __instance.pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyOriginalData))]
        private static void RecoverFromCorpse(NeuralData __instance, NeuralData other)
        {
            if (__instance.hostPawn?.Dead == true && Entry(other) is { } stored)
                Entry(__instance)?.CopyFrom(stored);
        }
    }
}
