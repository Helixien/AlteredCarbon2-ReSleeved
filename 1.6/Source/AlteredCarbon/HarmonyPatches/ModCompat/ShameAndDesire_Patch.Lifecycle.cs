using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
        public static class GuestProfile
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]);
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("SDGameComponent").GetMethod("Profile");

            public static void Postfix(Pawn __0, object __result)
            {
                if (__result != null && __0 != null && !editing && !Excluded(__0) && __0 != NeuralData.overwriting
                    && __0.HasNeuralStack(out var stack) && stack.needleCastingInto?.Needlecasted != true
                    && (bool)ShameAndDesireMemory.Property(__result, "Frozen"))
                    RestorePending(__0, InstalledEntry(stack), __result);
            }
        }

        private static void SnapshotInstalledProfile(Hediff_NeuralStack stack)
        {
            var pawn = stack.pawn;
            if (pawn == null || pawn.Dead || pawn.Discarded || editing || Excluded(pawn)
                || pawn == NeuralData.overwriting || stack.needleCastingInto?.Needlecasted == true
                || pawn.HasRemoteStack(out var remote) && remote.Needlecasted
                || InstalledEntry(stack) is not { duplicate: false } entry)
                return;
            var profile = ShameAndDesireCompatibilityEntry.ExistingProfile(pawn);
            if (profile != null)
            {
                entry.FetchData(pawn);
                ShameAndDesireMemory.Capture(entry, pawn);
                return;
            }
            entry.RefreshQuirks(pawn);
            if (entry.memories is ShameAndDesireMemory memory && memory.BelongsTo(pawn))
                ShameAndDesireMemory.Capture(entry, pawn);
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
                    if (!pawn.Spawned && pawn.HasNeuralStack(out var stack))
                        SnapshotInstalledProfile(stack);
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
                if (Excluded(pawn))
                    return false;
                if (!pawn.HasNeuralStack(out var stack))
                    return true;
                if (stack.needleCastingInto?.Needlecasted == true)
                    return false;
                if (!editing && pawn != NeuralData.overwriting && InstalledEntry(stack) is { } entry
                    && (entry.Pending || entry.QuirksPending || entry.recoverAfterRemoval))
                {
                    RestorePending(pawn, entry, data);
                    return !entry.Pending;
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
                if (Excluded(__0) || __0 == NeuralData.overwriting)
                    return false;
                return __0 == null || !__0.HasNeuralStack(out var stack)
                    || InstalledEntry(stack)?.memories is not ShameAndDesireMemory memory || !memory.BelongsTo(__0);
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
