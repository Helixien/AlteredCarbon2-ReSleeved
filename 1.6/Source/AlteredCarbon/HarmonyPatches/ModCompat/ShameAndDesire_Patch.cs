using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    [HarmonyPatch]
    public static partial class ShameAndDesire_Patch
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
                if (encounter == 0 || pawn == null)
                    return;
                if (Excluded(pawn))
                {
                    __result = false;
                    return;
                }
                bool casting = pawn.HasRemoteStack(out var remote) && remote.Needlecasted;
                if (!casting && !pawn.HasNeuralStack(out _))
                    return;
                if (!ShameAndDesireMemory.Eligible(pawn))
                {
                    __result = false;
                    return;
                }
                if (casting && ShameAndDesireMemory.CastWitness(remote, encounter) is bool witnessed)
                    __result = witnessed;
                if (__result)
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
            if (!editing && !synthetic && admittedPawn.GetValue(data) is Pawn pawn && pawn != NeuralData.overwriting
                && pawn.HasNeuralStack(out var stack) && stack.needleCastingInto?.Needlecasted != true
                && !pawn.IsDummyPawn() && !pawn.IsEmptySleeve())
                RestorePending(pawn, InstalledEntry(stack), data);
        }

        private static ShameAndDesireCompatibilityEntry InstalledEntry(Hediff_NeuralStack stack)
        {
            var data = ShameAndDesireMemory.Get<NeuralData>(stack, "neuralData");
            return data?.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
        }

        private static void RestorePending(Pawn pawn, ShameAndDesireCompatibilityEntry entry, object profile)
        {
            if (entry == null)
                return;
            bool retry = entry.RestoreFailed;
            bool sameOwner = entry.memories is ShameAndDesireMemory memory && memory.BelongsTo(pawn);
            bool recover = entry.recoverAfterRemoval && !entry.duplicate;
            if (recover && !sameOwner && !entry.Pending)
                return;
            if (!entry.RestoreIfPending(pawn, profile, recover && sameOwner))
                return;

            bool refresh = !recover && retry && sameOwner;
            ShameAndDesireMemory.Restore(entry, pawn, refresh, resuming: !recover && !retry);
            if (!entry.Pending)
                entry.recoverAfterRemoval = false;
            if (entry.memories == null && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                entry.duplicate = false;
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
            if (pawn == null || pawn.IsDummyPawn() || synthetic)
                return;
            RestoreThoughts.Detach(__instance);
            if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted
                && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return;
            ShameAndDesireMemory.Capture(Entry(__instance), pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyDataFrom))]
        private static void MarkDuplicate(NeuralData __instance, bool isDuplicateOperation)
        {
            RestoreThoughts.Detach(__instance);
            if (isDuplicateOperation && Entry(__instance) is { } entry)
            {
                entry.duplicate = true;
                (entry.memories as ShameAndDesireMemory)?.Duplicated();
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), "GetAllRelatedPawns")]
        private static void KeepOriginal(NeuralData __instance, ref Pawn oldOrigPawn)
        {
            if (oldOrigPawn == null || editing || synthetic)
                return;
            var entry = Entry(__instance);
            if (entry?.duplicate == true || !AlteredCarbonManager.Instance.suppressBodyChangeRegistration
                && entry?.memories is ShameAndDesireMemory memory && memory.Borrowed(oldOrigPawn))
                oldOrigPawn = null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.Needlecast))]
        private static void StopSourceInteractions(Hediff_RemoteStack __instance)
        {
            if (__instance.Source is Hediff_NeuralStack source && source.pawn != null)
                ShameAndDesireMemory.CancelInteractions(source.pawn);
        }

        [ThreadStatic] internal static Hediff_RemoteStack Returning;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.EndNeedlecasting))]
        private static void ReturnHistory(Hediff_RemoteStack __instance, out Hediff_RemoteStack __state)
        {
            __state = Returning;
            Returning = __instance;
            try
            {
                ShameAndDesireMemory.EndCast(__instance);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not return Shame & Desire needlecasting history: " + ex, 5402168);
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(Hediff_RemoteStack), nameof(Hediff_RemoteStack.EndNeedlecasting))]
        private static void EndReturn(Hediff_RemoteStack __state) => Returning = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.OverwritePawn))]
        private static void StopInteractions(NeuralData __instance, Pawn pawn, bool changeGlobalData)
        {
            if (!changeGlobalData || editing || synthetic || pawn.Dead || __instance.IsDummyPawn(pawn))
                return;
            bool temporary = AlteredCarbonManager.Instance.suppressBodyChangeRegistration;
            if (__instance.PawnID == pawn.thingIDNumber && Recipe_InstallNeuralStack.pawnToInstallStack != pawn && !temporary)
                return;

            var entry = Entry(__instance);
            if (entry is { HasProfile: false, memories: null } && __instance.PawnID > 0)
                ShameAndDesireMemory.RecoverArchive(entry, __instance.PawnID, __instance.hostPawn);
            if (!temporary && entry?.duplicate != true && __instance.hostPawn is { Dead: false } source
                && source != pawn && !source.IsDummyPawn() && !source.IsEmptySleeve()
                && __instance.sourceStack == AC_DefOf.AC_ActiveArchotechStack)
                ShameAndDesireMemory.CancelInteractions(source);

            ShameAndDesireMemory.CancelInteractions(pawn);
            if (entry == null)
                return;
            if (temporary && Returning == null && pawn.HasRemoteStack(out var remote) && remote.Needlecasted)
            {
                try
                {
                    ShameAndDesireMemory.BeginCast(remote, __instance, entry);
                }
                catch (Exception ex)
                {
                    Log.WarningOnce("[Altered Carbon] Could not separate Shame & Desire needlecasting history: " + ex, 5402169);
                }
            }
            if (!temporary && (__instance.PawnID != pawn.thingIDNumber
                || entry.memories is ShameAndDesireMemory memory && memory.Borrowed(pawn)))
                ShameAndDesireMemory.Displace(pawn);
            if (entry.memories == null || !ShameAndDesireMemory.Eligible(pawn))
            {
                ShameAndDesireMemory.Vacate(pawn);
                if (!entry.HasProfile)
                {
                    bool duplicate = entry.duplicate;
                    entry.ClearForEmptySleeve();
                    entry.duplicate = duplicate;
                }
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void RestoreMemories(NeuralData __instance, Pawn pawn)
        {
            if (editing || synthetic || __instance.IsDummyPawn(pawn))
                return;
            var entry = Entry(__instance);
            bool refresh = __instance.PawnID == pawn.thingIDNumber && __instance.hostPawn == pawn
                && !(entry?.memories is ShameAndDesireMemory memory && memory.Borrowed(pawn));
            ShameAndDesireMemory.Restore(entry, pawn, refresh);
            if (entry is { duplicate: true, memories: null, Pending: false } && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                entry.duplicate = false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
        private static void CaptureBeforeDeath(Pawn __instance)
        {
            if (synthetic || __instance.Dead || __instance.IsEmptySleeve() || __instance.IsDummyPawn())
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
            if (__instance.hostPawn?.Dead != true || Entry(__instance) is not { } target)
                return;
            if (Entry(other) is { HasProfile: true } stored && (stored.memories != null || stored.Pending || !target.HasProfile))
                target.CopyFrom(stored);
            else if (!target.HasProfile)
                ShameAndDesireMemory.RecoverArchive(target, __instance.PawnID, __instance.hostPawn);
        }
    }
}
