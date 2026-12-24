using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        [ThreadStatic] private static bool editing;
        [ThreadStatic] private static bool synthetic;
        [ThreadStatic] private static bool building;

        private static bool Excluded(Pawn pawn) => pawn != null && (building || synthetic || pawn.IsDummyPawn()
            || AlteredCarbonManager.Instance?.emptySleeves?.Contains(pawn) == true);

        private static readonly ConditionalWeakTable<Pawn, PendingCastProfile> castProfiles = new();

        private sealed class PendingCastProfile : IExposable
        {
            public ShameAndDesireCompatibilityEntry entry;
            public bool projecting, died, retrying;

            public void KeepQuirksOnly()
            {
                var quirks = new ShameAndDesireCompatibilityEntry(entry.modIdentifier);
                quirks.ClearForEmptySleeve();
                quirks.PreservePendingQuirks(entry);
                entry = quirks;
            }

            public void ExposeData()
            {
                Scribe_Deep.Look(ref entry, "profile");
                Scribe_Values.Look(ref projecting, "projecting");
                Scribe_Values.Look(ref died, "died");
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Pawn), "ExposeData")]
        private static void SaveCastProfile(Pawn __instance)
        {
            ShameAndDesireMemory.ExposePregnancy(__instance);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (castProfiles.TryGetValue(__instance, out var saved))
                    Scribe_Deep.Look(ref saved, "ac2SDCastProfile");
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                PendingCastProfile saved = null;
                Scribe_Deep.Look(ref saved, "ac2SDCastProfile");
                castProfiles.Remove(__instance);
                if (saved?.entry is { HasProfile: true })
                    castProfiles.Add(__instance, saved);
            }
        }

        private static ShameAndDesireCompatibilityEntry RecoveringCast(Pawn pawn, out Hediff_RemoteStack remote)
        {
            if (pawn.HasRemoteStack(out remote) && remote.Needlecasted && remote.pawn == pawn
                && StoredEntry(remote.originalPawnData) is { recoverAfterRemoval: true, memories: ShameAndDesireMemory memory } host
                && memory.BelongsTo(pawn))
                return host;
            return null;
        }

        private static NeuralData SourceData(Hediff_RemoteStack remote) =>
            remote.Source == null ? null : ShameAndDesireMemory.Get<NeuralData>(remote.Source, "neuralData");

        internal static bool WaitingForCast(Pawn pawn) => pawn != null
            && (castProfiles.TryGetValue(pawn, out var pending) && pending.entry.Pending || RecoveringCast(pawn, out _) != null);

        private static void RememberCastProfile(Pawn pawn, ShameAndDesireCompatibilityEntry entry, bool projecting)
        {
            castProfiles.Remove(pawn);
            if (!projecting && pawn.Dead)
            {
                ShameAndDesireMemory.Vacate(pawn, preserveBody: true);
                entry?.MarkRestoreFailed(pawn);
            }
            if (entry == null || !entry.HasProfile || !entry.Pending && !entry.QuirksPending)
                return;
            var pending = new PendingCastProfile { entry = entry, projecting = projecting, died = pawn.Dead };
            if (!entry.Pending)
                pending.KeepQuirksOnly();
            else if (!projecting && entry.memories is ShameAndDesireMemory memory)
                memory.ReleaseCast();
            castProfiles.Add(pawn, pending);
        }

        private static bool ResumeCastProfile(Pawn pawn, object profile)
        {
            var host = RecoveringCast(pawn, out var channel);
            if (!castProfiles.TryGetValue(pawn, out var pending) && host == null)
            {
                if (channel?.Needlecasted == true && channel.pawn == pawn
                    && StoredEntry(SourceData(channel)) is { Pending: false, memories: ShameAndDesireMemory projected } sourceEntry
                    && projected.ThemesPending && CanTransferProfile(pawn)
                    && StoredEntry(channel.originalPawnData)?.memories is ShameAndDesireMemory original
                    && original.MatchesCast(channel, sourceEntry))
                    return projected.ResumeThemes(pawn, profile, projection: true);
                return true;
            }
            if (pending?.retrying == true || !CanTransferProfile(pawn))
                return false;
            if (host != null)
            {
                var source = StoredEntry(SourceData(channel));
                if (source is not { HasProfile: true, memories: ShameAndDesireMemory }
                    || !((ShameAndDesireMemory)host.memories).MatchesCast(channel, source))
                    return false;
                if (pending == null)
                {
                    var incoming = new ShameAndDesireCompatibilityEntry(source.modIdentifier);
                    incoming.CopyFrom(source);
                    pending = new PendingCastProfile { entry = incoming, projecting = true };
                    castProfiles.Add(pawn, pending);
                }
            }
            if (pending.projecting && (!pawn.HasRemoteStack(out var remote) || !remote.Needlecasted))
            {
                castProfiles.Remove(pawn);
                return true;
            }
            var entry = pending.entry;
            pending.retrying = true;
            try
            {
                if (entry.RestoreIfPending(pawn, profile, recover: host != null))
                {
                    if (pending.died && entry.memories is ShameAndDesireMemory memory)
                        memory.AfterResurrection();
                    ShameAndDesireMemory.Restore(entry, pawn, needlecast: true);
                    if (!entry.Pending && entry.QuirksPending)
                        pending.KeepQuirksOnly();
                }
                if (!entry.Pending && pending.projecting && host != null)
                    host.recoverAfterRemoval = false;
                if (!entry.Pending && !entry.QuirksPending)
                    castProfiles.Remove(pawn);
                return !entry.Pending;
            }
            finally
            {
                pending.retrying = false;
            }
        }

        [HarmonyPatch]
        public static class Eligibility
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);

            public static IEnumerable<MethodBase> TargetMethods()
            {
                var gate = ShameAndDesireMemory.SD("SDGate");
                var component = ShameAndDesireMemory.SD("SDGameComponent");
                var identity = ShameAndDesireMemory.SD("SDIdentity");
                yield return gate.GetMethod("Allowed");
                yield return gate.GetMethod("PartnerAllowed");
                foreach (var name in new[] { "Find", "For", "FindGuest", "Profile" })
                    yield return component.GetMethod(name);
                yield return identity.GetMethod("Grant");
                yield return identity.GetMethod("GrantQuirk");
            }

            public static bool Prefix(Pawn __0) => !Excluded(__0);
        }

        [HarmonyPatch]
        public static class CarryLookup
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("SDGameComponent").GetMethod("Find");

            public static void Postfix(Pawn __0, ref object __result)
            {
                if (__result == null && __0 != null)
                    __result = ShameAndDesireCompatibilityEntry.CarryProfile(__0);
            }
        }

        [HarmonyPatch]
        public static class CourtshipChoice
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && TargetMethod() != null;
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("Courting"), "Choose");

            public static void Postfix(Pawn __0, object __1, Pawn __result)
            {
                if (__result != null && !editing && !Excluded(__0) && __result.HasRemoteStack(out var remote) && remote.Needlecasted)
                    ShameAndDesireMemory.NewCourtship(remote, __0, __1);
            }
        }

        [HarmonyPatch]
        public static class GuestProfile
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("SDGameComponent").GetMethod("Profile");

            public static void Postfix(Pawn __0, object __result)
            {
                if (__result == null || __0 == null || editing || Excluded(__0) || __0 == NeuralData.overwriting)
                    return;
                if (ResumeCastProfile(__0, __result) && __0.HasNeuralStack(out var stack)
                    && stack.needleCastingInto?.Needlecasted != true && InstalledEntry(stack) is { } entry
                    && ((bool)ShameAndDesireMemory.Property(__result, "Frozen")
                        || entry.memories is ShameAndDesireMemory { ThemesPending: true }))
                    RestorePending(__0, entry, __result);
            }
        }

        private static bool CanTransferProfile(Pawn pawn) => pawn != null && !pawn.Dead && !pawn.Discarded && !editing
            && !Excluded(pawn) && !pawn.IsEmptySleeve() && pawn != NeuralData.overwriting && ShameAndDesireMemory.Eligible(pawn);

        private static void SnapshotInstalledProfile(Hediff_NeuralStack stack)
        {
            var pawn = stack.pawn;
            if (!CanTransferProfile(pawn))
                return;
            if (stack.needleCastingInto is { Needlecasted: true } channel)
            {
                if (channel.sourceHediff == stack)
                    SnapshotProjection(channel);
                return;
            }
            if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted)
                return;
            var data = ShameAndDesireMemory.Get<NeuralData>(stack, "neuralData");
            if (data == null)
                return;
            var entry = StoredEntry(data);
            if (entry != null)
            {
                if (!entry.duplicate && !entry.recoverAfterRemoval)
                    ShameAndDesireMemory.CaptureProfile(entry, pawn, installed: true);
                return;
            }
            if (data.PawnID > 0 && data.PawnID != pawn.thingIDNumber)
                return;
            var backup = new ShameAndDesireCompatibilityEntry("eagleowl.sd.core");
            ShameAndDesireMemory.CaptureProfile(backup, pawn, installed: true);
            if (backup.HasProfile && !backup.CaptureFailed)
                (data.modCompatibilityEntries ??= new()).Add(backup);
        }

        private static void SnapshotProjection(Hediff_RemoteStack remote)
        {
            var pawn = remote.pawn;
            if (!CanTransferProfile(pawn) || !pawn.HasRemoteStack(out var current) || current != remote
                || WaitingForCast(pawn) || Returning != null
                || StoredEntry(remote.originalPawnData)?.memories is not ShameAndDesireMemory host
                || StoredEntry(SourceData(remote)) is not { Pending: false } source
                || !host.MatchesCast(remote, source) || ShameAndDesireCompatibilityEntry.ExistingProfile(pawn) == null)
                return;
            var snapshot = source.CaptureBackup();
            if (castProfiles.TryGetValue(pawn, out var pending))
                snapshot.PreservePendingQuirks(pending.entry);
            ShameAndDesireMemory.CaptureProfile(snapshot, pawn);
            if (!snapshot.CaptureFailed && snapshot.HasProfile && snapshot.memories is ShameAndDesireMemory)
                source.CopyFrom(snapshot);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralStack), nameof(NeuralStack.ExposeData))]
        private static void SaveStoredProjection(NeuralStack __instance)
        {
            if (Scribe.mode == LoadSaveMode.Saving && __instance.needleCastingInto is { Needlecasted: true } remote
                && remote.sourceStack == __instance)
                SnapshotProjection(remote);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_NeuralStack), nameof(Hediff_NeuralStack.ExposeData))]
        private static void SaveInstalledProfile(Hediff_NeuralStack __instance)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
                SnapshotInstalledProfile(__instance);
        }

        [HarmonyPatch]
        public static class DepartingGuests
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && TargetMethod() != null;
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("SDGameComponent"), "SortGuests");

            public static void Prefix(object __instance)
            {
                var guests = ShameAndDesireMemory.Get<System.Collections.IDictionary>(__instance, "guests");
                foreach (Pawn pawn in guests.Keys)
                {
                    if (pawn.Spawned)
                        continue;
                    if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted)
                        SnapshotProjection(remote);
                    else if (pawn.HasNeuralStack(out var stack))
                        SnapshotInstalledProfile(stack);
                }
            }
        }

        [HarmonyPatch]
        public static class ProfileUpdates
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);

            public static IEnumerable<MethodBase> TargetMethods()
            {
                var component = ShameAndDesireMemory.SD("SDGameComponent");
                yield return AccessTools.Method(component, "TickPawn");
                yield return component.GetMethod("AwayDaily");
            }

            public static bool Prefix(object __0) => Resume(__0);

            internal static bool Resume(object data)
            {
                if (admittedPawn?.GetValue(data) is not Pawn pawn)
                    return true;
                if (Excluded(pawn) || !ResumeCastProfile(pawn, data))
                    return false;
                if (!pawn.HasNeuralStack(out var stack))
                    return true;
                if (stack.needleCastingInto?.Needlecasted == true)
                    return false;
                if (!editing && pawn != NeuralData.overwriting && InstalledEntry(stack) is { } entry
                    && (entry.Pending || entry.QuirksPending || entry.recoverAfterRemoval
                        || !entry.duplicate && entry.memories is ShameAndDesireMemory { ThemesPending: true } stored && stored.BelongsTo(pawn)))
                {
                    RestorePending(pawn, entry, data);
                    return !entry.Pending && (entry.duplicate || entry.memories is not ShameAndDesireMemory { ThemesPending: true } memory
                        || !memory.BelongsTo(pawn));
                }
                return true;
            }
        }

        [HarmonyPatch]
        public static class Backstory
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("Detection.PawnBackstory").GetMethod("Build");
            public static bool Prefix(Pawn __0)
            {
                if (Excluded(__0) || __0 == NeuralData.overwriting || WaitingForCast(__0))
                    return false;
                if (__0 == null || !__0.HasNeuralStack(out var stack)
                    || InstalledEntry(stack) is not { memories: ShameAndDesireMemory memory } entry)
                    return true;
                return !entry.PendingFor(__0) && !memory.BelongsTo(__0);
            }
        }

        [HarmonyPatch]
        public static class Journal
        {
            private static MethodInfo target;

            public static bool Prepare()
            {
                if (!ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]))
                    return false;
                target = ShameAndDesireMemory.SD("NarrativeState")?.GetMethod("For");
                return target != null;
            }

            public static MethodBase TargetMethod() => target;

            public static bool Prefix(Pawn __0, ref object __result)
            {
                if (!Excluded(__0) && __0 != replaying && !(editing && __0 == NeuralData.overwriting))
                    return true;
                __result = Activator.CreateInstance(target.ReturnType);
                return false;
            }
        }

        [HarmonyPatch]
        public static class RestoreSleeves
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("SDGameComponent").GetMethod("FinalizeInit");

            public static void Prefix()
            {
                if (AlteredCarbonManager.Instance?.emptySleeves is not { } sleeves)
                    return;
                foreach (var pawn in sleeves.ToList())
                    VacateSleeve(pawn);
            }

            public static void Postfix()
            {
                var component = ShameAndDesireMemory.SD("SDGameComponent");
                foreach (var data in (System.Collections.IEnumerable)ShameAndDesireMemory.Property(component, "All"))
                    if (data != null)
                        ProfileUpdates.Resume(data);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.CreateEmptySleeve))]
        private static void CreatedSleeve(Pawn pawn) => VacateSleeve(pawn);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.MakeEmptySleeve))]
        private static void VacateSleeve(Pawn pawn)
        {
            if (pawn == null || pawn.IsDummyPawn() || !pawn.IsEmptySleeve())
                return;
            castProfiles.Remove(pawn);
            ShameAndDesireMemory.CancelInteractions(pawn);
            ShameAndDesireMemory.Vacate(pawn);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.CreateEmptyPawn))]
        private static void BeginBuilding(out bool __state)
        {
            __state = building;
            building = true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.CreateEmptyPawn))]
        private static void EndBuilding(bool __state) => building = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Recipe_EditActiveNeuralStack), nameof(Recipe_EditActiveNeuralStack.Notify_IterationCompleted))]
        private static void BeginEdit(out bool __state)
        {
            __state = editing;
            editing = true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(Recipe_EditActiveNeuralStack), nameof(Recipe_EditActiveNeuralStack.Notify_IterationCompleted))]
        private static void EndEdit(bool __state) => editing = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralStack), nameof(NeuralStack.KillInnerPawn))]
        private static void BeginSynthetic(out bool __state)
        {
            __state = synthetic;
            synthetic = true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(NeuralStack), nameof(NeuralStack.KillInnerPawn))]
        private static void EndSynthetic(bool __state) => synthetic = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ShameAndDesireCompatibilityEntry), nameof(ShameAndDesireCompatibilityEntry.SetData))]
        private static bool ApplyProfile(Pawn pawn) => !editing && !Excluded(pawn);
    }
}
