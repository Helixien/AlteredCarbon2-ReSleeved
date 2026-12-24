using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    public static partial class ShameAndDesire_Patch
    {
        [ThreadStatic] private static Pawn replaying;
        [ThreadStatic] private static Pawn assigningCopy;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(StackGroupData), "AssignRelationships", new[] { typeof(Pawn), typeof(Pawn) })]
        private static void BeginCopyRelations(Pawn copy, out Pawn __state)
        {
            __state = assigningCopy;
            assigningCopy = copy;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(StackGroupData), "AssignRelationships", new[] { typeof(Pawn), typeof(Pawn) })]
        private static void EndCopyRelations(Pawn __state) => assigningCopy = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void ProtectCastThoughts(out Dictionary<Thought_Memory, Pawn> __state)
        {
            __state = null;
            if (!AlteredCarbonManager.Instance.suppressBodyChangeRegistration || editing || synthetic)
                return;
            __state = new();
            foreach (var holder in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                if (holder?.needs?.mood?.thoughts?.memories?.Memories is { } thoughts)
                    foreach (var thought in thoughts)
                        if (thought.otherPawn != null && RestoreThoughts.Personal(thought))
                            __state[thought] = thought.otherPawn;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void RestoreCastThoughts(Dictionary<Thought_Memory, Pawn> __state)
        {
            if (__state != null)
                foreach (var pair in __state)
                    pair.Key.otherPawn = pair.Value;
        }

        [HarmonyPatch(typeof(PawnData), "RestoreThoughts")]
        public static class RestoreThoughts
        {
            private static Func<ModContentPack, bool> isFamily;

            public static bool Prepare()
            {
                if (!ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]))
                    return false;
                var method = ShameAndDesireMemory.SD("SDTexts")?.GetMethod("IsFamily");
                if (method != null)
                    isFamily = (Func<ModContentPack, bool>)method.CreateDelegate(typeof(Func<ModContentPack, bool>));
                return true;
            }

            internal static bool Personal(Thought_Memory thought)
            {
                var pack = thought?.def?.modContentPack;
                return isFamily?.Invoke(pack) ?? pack?.PackageId?.StartsWith("eagleowl.sd.", StringComparison.OrdinalIgnoreCase) == true;
            }

            private static Thought_Memory Independent(Thought_Memory thought)
            {
                if (!Personal(thought))
                    return thought;
                var copy = CopyListHelper.Clone(thought);
                if (thought.GetType().GetField("alsoFelt") is { } field && field.GetValue(thought) is List<string> feelings)
                    field.SetValue(copy, new List<string>(feelings));
                return copy;
            }

            internal static void Detach(NeuralData data)
            {
                if (data.thoughts == null)
                    return;
                for (int i = 0; i < data.thoughts.Count; i++)
                    data.thoughts[i] = Independent(data.thoughts[i]);
            }

            internal static void ForgetOccupant(Pawn pawn)
            {
                foreach (var other in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                {
                    if (other == pawn || other?.needs?.mood?.thoughts?.memories is not { } memories)
                        continue;
                    for (int i = memories.Memories.Count - 1; i >= 0; i--)
                    {
                        var thought = memories.Memories[i];
                        if (thought.otherPawn == pawn && Personal(thought))
                            memories.RemoveMemory(thought);
                    }
                }
            }

            public static void Prefix(PawnData __instance, Pawn pawn, PawnRestoreOptions options,
                out (Pawn previous, List<Thought_Memory> original) __state)
            {
                __state = (replaying, __instance.thoughts);
                if (__instance is not NeuralData)
                    return;

                replaying = pawn;
                bool eligible = !Excluded(pawn) && !options.IsDummyRestoration && ShameAndDesireMemory.Eligible(pawn);
                bool preserve = editing || !options.ChangeGlobalState;
                bool Valid(Thought_Memory thought)
                {
                    var other = thought.otherPawn == null ? null : AlteredCarbonManager.Instance.GetCurrentBody(thought.otherPawn);
                    return other != pawn && ShameAndDesireMemory.PartnerAllowed(other);
                }

                var stored = __instance.thoughts;
                bool Keep(Thought_Memory thought) => !Personal(thought) || eligible && !preserve && Valid(thought);
                if (preserve || stored?.Any(Personal) == true)
                {
                    var filtered = stored?.Where(Keep).Select(Independent).ToList() ?? new List<Thought_Memory>();
                    if (eligible && preserve && pawn.needs?.mood?.thoughts?.memories?.Memories is { } live)
                        filtered.AddRange(live.Where(thought => Personal(thought) && Valid(thought)));
                    __instance.thoughts = filtered;
                }
            }

            public static void Finalizer(PawnData __instance, (Pawn previous, List<Thought_Memory> original) __state)
            {
                if (__instance is NeuralData)
                {
                    __instance.thoughts = __state.original;
                    replaying = __state.previous;
                }
            }
        }

        private static bool Replaying(object handler) => replaying != null && ShameAndDesireMemory.Get<Pawn>(handler, "pawn") == replaying;

        [HarmonyPatch]
        public static class MemoryBefore
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && TargetMethod() != null;
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("MemoryGainPatch"), "Prefix");

            public static bool Prefix(object __0, Thought_Memory __1, Pawn __2, ref bool __result)
            {
                if (assigningCopy != null && __2 == assigningCopy && RestoreThoughts.Personal(__1))
                {
                    __result = false;
                    return false;
                }
                if (!Replaying(__0))
                    return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch]
        public static class MemoryAfter
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && TargetMethod() != null;
            public static MethodBase TargetMethod() => AccessTools.Method(ShameAndDesireMemory.SD("MemoryGainPatch"), "Postfix");
            public static bool Prefix(object __0, Thought_Memory __1, Pawn __2) =>
                !Replaying(__0) && !(assigningCopy != null && __2 == assigningCopy && RestoreThoughts.Personal(__1));
        }

        [HarmonyPatch]
        public static class TraitChanges
        {
            public static bool Prepare() => ModLister.AnyModActiveNoSuffix(["eagleowl.sd.core"]) && TargetMethod() != null;
            public static MethodBase TargetMethod() => ShameAndDesireMemory.SD("BodyEvents")?.GetMethod("RaiseTraitsChanged");
            public static bool Prefix(Pawn __0) => !Excluded(__0) && __0 != NeuralData.overwriting;
        }
    }
}
