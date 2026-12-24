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

        private static class DormantStacks
        {
            private static bool installed;

            internal static void Loaded(ShameAndDesireCompatibilityEntry entry)
            {
                if (installed || entry.isActive)
                    return;
                try
                {
                    SetHooks(true);
                    installed = true;
                }
                catch (Exception exception)
                {
                    SetHooks(false);
                    Log.WarningOnce("[Altered Carbon] Could not preserve dormant Shame & Desire stacks: " + exception, 5402170);
                }
            }

            private static void SetHooks(bool enable)
            {
                Hook(typeof(NeuralData), nameof(NeuralData.CopyOriginalData), nameof(CopyProfile));
                Hook(typeof(NeuralData), nameof(NeuralData.CopyDataFrom), nameof(MarkCopy));
                Hook(typeof(NeuralData), nameof(NeuralData.OverwritePawn), nameof(QueueRestore));
                Hook(typeof(Game), nameof(Game.Dispose), nameof(Unload));

                void Hook(Type type, string name, string handler)
                {
                    var original = AccessTools.Method(type, name);
                    var method = AccessTools.Method(typeof(DormantStacks), handler);
                    if (enable)
                        AC_Utils.harmony.Patch(original, postfix: new HarmonyMethod(method));
                    else if (original != null && method != null)
                        AC_Utils.harmony.Unpatch(original, method);
                }
            }

            private static void Unload(Game __instance)
            {
                if (Current.Game != null && __instance != Current.Game)
                    return;
                SetHooks(false);
                installed = false;
            }

            private static ShameAndDesireCompatibilityEntry Dormant(NeuralData data)
            {
                if (data?.modCompatibilityEntries != null)
                    foreach (var entry in data.modCompatibilityEntries)
                        if (entry is ShameAndDesireCompatibilityEntry { isActive: false } stored)
                            return stored;
                return null;
            }

            private static void CopyProfile(NeuralData __instance, NeuralData other)
            {
                if (__instance == other)
                    return;
                var source = Dormant(other);
                var target = Dormant(__instance);
                if (source == null)
                {
                    if (target != null)
                        __instance.modCompatibilityEntries.Remove(target);
                    return;
                }
                var copy = new ShameAndDesireCompatibilityEntry { modIdentifier = source.modIdentifier };
                copy.CopyFrom(source);
                if (target == null)
                    (__instance.modCompatibilityEntries ??= new()).Add(copy);
                else
                    __instance.modCompatibilityEntries[__instance.modCompatibilityEntries.IndexOf(target)] = copy;
            }

            private static void MarkCopy(NeuralData __instance, NeuralData other, bool isDuplicateOperation)
            {
                if (isDuplicateOperation && __instance != other)
                    Dormant(__instance)?.MarkDormantCopy();
            }

            private static void QueueRestore(NeuralData __instance, Pawn pawn, bool changeGlobalData)
            {
                if (changeGlobalData && pawn != null && __instance.hostPawn == pawn && Dormant(__instance) is { } entry
                    && !__instance.IsDummyPawn(pawn) && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                    entry.AwaitInstallation(pawn);
            }
        }

        public static bool Prepare()
        {
            bool active = ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            ShameAndDesireCompatibilityEntry.DormantLoaded = active
                ? entry => (entry.memories as ShameAndDesireMemory)?.Duplicated() : DormantStacks.Loaded;
            if (!active)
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
                && !Excluded(pawn) && ResumeCastProfile(pawn, data)
                && pawn.HasNeuralStack(out var stack) && stack.needleCastingInto?.Needlecasted != true)
                RestorePending(pawn, InstalledEntry(stack), data);
        }

        private static ShameAndDesireCompatibilityEntry InstalledEntry(Hediff_NeuralStack stack)
        {
            return StoredEntry(ShameAndDesireMemory.Get<NeuralData>(stack, "neuralData"));
        }

        private static ShameAndDesireCompatibilityEntry StoredEntry(NeuralData data)
        {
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
            {
                if (!entry.Pending && !recover && !entry.duplicate && entry.memories is ShameAndDesireMemory installed)
                    installed.ResumeThemes(pawn, profile);
                return;
            }

            bool caster = !recover && entry.memories is ShameAndDesireMemory stored && stored.ReturningTo(pawn);
            bool refresh = !recover && retry && sameOwner;
            ShameAndDesireMemory.Restore(entry, pawn, refresh, resuming: !recover && !retry, needlecast: caster);
            if (!entry.Pending)
                entry.recoverAfterRemoval = false;
            if (entry.memories == null && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                entry.duplicate = false;
        }

        private static ShameAndDesireCompatibilityEntry Entry(NeuralData data)
        {
            return data?.ModCompatibilityEntries.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyFromPawn))]
        private static void BeforeCapture(NeuralData __instance,
            out (ShameAndDesireCompatibilityEntry entry, ShameAndDesireCompatibilityEntry previous) __state)
        {
            var entry = Entry(__instance);
            __state = (entry, entry?.CaptureBackup());
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyFromPawn))]
        private static void FinishCapture(NeuralData __instance, Pawn pawn, Exception __exception,
            (ShameAndDesireCompatibilityEntry entry, ShameAndDesireCompatibilityEntry previous) __state)
        {
            if (__state.entry == null)
                return;
            bool skipped = false;
            bool failed = true;
            try
            {
                if (__exception == null)
                {
                    skipped = !CaptureMemories(__instance, pawn);
                    failed = __state.entry.CaptureFailed;
                }
            }
            finally
            {
                if (failed || skipped)
                    __state.entry.RollbackCapture(__state.previous, failed);
            }
        }

        private static bool CaptureMemories(NeuralData data, Pawn pawn)
        {
            if (pawn == null || pawn.IsDummyPawn() || synthetic)
                return false;
            RestoreThoughts.Detach(data);
            if (RecoveringCast(pawn, out _) != null)
                return false;
            if (castProfiles.TryGetValue(pawn, out var pending) && pending.entry.Pending)
            {
                if (pending.projecting || Returning?.pawn == pawn)
                    return false;
                Entry(data)?.CopyFrom(pending.entry);
                return true;
            }
            if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted
                && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return false;
            var entry = Entry(data);
            if (pending != null)
                entry?.PreservePendingQuirks(pending.entry);
            ShameAndDesireMemory.Capture(entry, pawn);
            return true;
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

            if (!temporary || Returning == null)
                castProfiles.Remove(pawn);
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
            if (temporary && Returning?.pawn == pawn && Returning.originalPawnData == __instance)
                ShameAndDesireMemory.LeaveInfidelity(pawn.thingIDNumber);
            if (!temporary && (__instance.PawnID != pawn.thingIDNumber
                || entry.memories is ShameAndDesireMemory memory && memory.Borrowed(pawn)))
                ShameAndDesireMemory.Displace(pawn);
            if (entry.memories == null || !ShameAndDesireMemory.Eligible(pawn))
            {
                ShameAndDesireMemory.Vacate(pawn, preserveBody: temporary);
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
            if (Returning?.pawn == pawn && Returning.originalPawnData == __instance)
                RememberCastProfile(pawn, entry, projecting: false);
            else if (Returning == null && AlteredCarbonManager.Instance.suppressBodyChangeRegistration
                && pawn.HasRemoteStack(out var remote) && remote.Needlecasted && remote.originalPawnData != __instance)
                RememberCastProfile(pawn, entry, projecting: true);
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
                ShameAndDesireMemory.CaptureProfile(Entry(stack.NeuralData), stack.needleCastingInto?.pawn ?? __instance);
            else if (__instance.HasRemoteStack(out var remote) && remote.Needlecasted)
                ShameAndDesireMemory.CaptureProfile(Entry(remote.Source.NeuralData), __instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Hediff_NeuralStack), nameof(Hediff_NeuralStack.PostRemoved))]
        private static void CaptureBeforeRemoval(Hediff_NeuralStack __instance)
        {
            if (__instance.def == AC_DefOf.AC_ArchotechStack && !__instance.preventSpawningStack
                && !__instance.preventKill && !__instance.pawn.Dead)
                ShameAndDesireMemory.CaptureProfile(Entry(__instance.NeuralData), __instance.needleCastingInto?.pawn ?? __instance.pawn);
        }

        private static void RecoverFromImplant(Pawn pawn, NeuralData other, ShameAndDesireCompatibilityEntry target)
        {
            if (pawn.IsEmptySleeve() || !pawn.HasNeuralStack(out var stack)
                || InstalledEntry(stack) is not { HasProfile: true } backup || Entry(other) != backup)
                return;

            bool waiting = backup.PendingFor(pawn);
            bool sameOwner = backup.memories is ShameAndDesireMemory memory && memory.BelongsTo(pawn);
            if (!waiting && (backup.Pending || backup.memories != null && !sameOwner))
                return;

            if (target.CaptureFailed || backup.recoverAfterRemoval || backup.RestoreFailed)
            {
                target.CopyFrom(backup);
                return;
            }
            if (waiting || !target.HasProfile || target.memories == null && sameOwner)
            {
                target.CopyFrom(backup);
                if (sameOwner && ShameAndDesireCompatibilityEntry.ExistingProfile(pawn) == null)
                {
                    if (waiting)
                        ShameAndDesireMemory.Capture(target, pawn);
                    else
                        ShameAndDesireMemory.CaptureProfile(target, pawn, installed: true);
                }
                return;
            }
            target.PreservePendingQuirks(backup);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyOriginalData))]
        private static void RecoverFromCorpse(NeuralData __instance, NeuralData other)
        {
            var pawn = __instance.hostPawn;
            if (pawn == null || pawn.IsDummyPawn() || synthetic || Entry(__instance) is not { } target)
                return;
            if (!pawn.Dead)
            {
                RecoverFromImplant(pawn, other, target);
                return;
            }
            if (Entry(other) is { HasProfile: true } stored && (stored.memories != null || stored.Pending || !target.HasProfile))
                target.CopyFrom(stored);
            else if (!target.HasProfile)
                ShameAndDesireMemory.RecoverArchive(target, __instance.PawnID, pawn);
        }
    }
}
