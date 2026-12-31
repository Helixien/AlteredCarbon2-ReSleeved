using System;
using System.Linq;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;
using Verse.AI;

namespace AlteredCarbon
{
    [HarmonyPatch]
    public static class LactationExpansion_Patch
    {
        public static bool Prepare() => ModsConfig.BiotechActive && ModLister.AnyModActiveNoSuffix(["Euterpe.MilkyTitfuck"]);

        private static LactationExpansionCompatibilityEntry Entry(NeuralData data)
        {
            return data?.ModCompatibilityEntries.OfType<LactationExpansionCompatibilityEntry>().FirstOrDefault();
        }

        internal static LactationExpansionCompatibilityEntry CurrentEntry(Pawn pawn)
        {
            var stack = pawn.GetRemoteStack()?.Source ?? pawn.GetNeuralStack();
            if (stack == null || pawn.Dead || pawn.IsDummyPawn() || pawn.IsEmptySleeve())
                return null;

            return Entry(stack.NeuralData);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
        private static void RememberPermission(Hediff __0)
        {
            if (__0?.def == HediffDefOf.Lactating)
                CurrentEntry(__0.pawn)?.FetchData(__0.pawn);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyFromPawn))]
        private static void RecoverCasterPermission(NeuralData __instance, Pawn pawn)
        {
            if (pawn.HasNeuralStack(out var caster) && caster.Needlecasting && caster.NeuralData != __instance)
                Entry(__instance)?.RecoverFrom(Entry(caster.NeuralData));
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), nameof(NeuralData.CopyOriginalData))]
        private static void RecoverStoredPermission(NeuralData __instance, NeuralData other)
        {
            if (__instance.hostPawn != null)
                Entry(__instance)?.RecoverFrom(Entry(other));
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NeuralData), "OverwriteRelationships")]
        private static void OnMindTransfer(NeuralData __instance, Pawn pawn)
        {
            if (pawn.Dead || __instance.IsDummyPawn(pawn) || (__instance.host?.Destroyed == true && pawn.ParentHolder == null))
                return;

            if (__instance.PawnID == pawn.thingIDNumber && Recipe_InstallNeuralStack.pawnToInstallStack != pawn
                && !AlteredCarbonManager.Instance.suppressBodyChangeRegistration)
                return;

            CancelJobs(pawn, IsMilkingJob);
            if (pawn.Map == null)
                return;

            Predicate<Job> targetsPawn = job => IsMilkingJob(job) && job.targetA.Thing == pawn;
            foreach (var other in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (other != pawn)
                    CancelJobs(other, targetsPawn);
            }
        }

        private static bool IsMilkingJob(Job job)
        {
            return job?.def?.defName is "SEX_MilkSelf" or "SEX_MilkColonist" or "SEX_MilkPrisoner" or "SEX_GetMilkedPrisoner";
        }

        private static void CancelJobs(Pawn pawn, Predicate<Job> matches)
        {
            var jobs = pawn.jobs;
            if (jobs == null)
                return;

            if (jobs.jobQueue.Count > 0)
                jobs.jobQueue.RemoveAll(pawn, matches);
            if (matches(jobs.curJob))
                jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AC_Utils), nameof(AC_Utils.ClonePawn))]
        private static void RebindLactation(Pawn __result)
        {
            // The cloned comp still points to the food need of the original pawn.
            var production = (__result.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Lactating) as HediffWithComps)
                ?.comps?.Find(static comp => comp.GetType() == LactationExpansion.ProductionType);
            if (production != null)
                LactationExpansion.ProductionType.GetField("parentFoodNeed")?.SetValue(production, __result.needs?.food);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Building_SleeveGestator), nameof(Building_SleeveGestator.FinishGrowth))]
        private static void RefreshLactation(Building_SleeveGestator __instance)
        {
            if (__instance.InnerPawn?.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Lactating) is HediffWithComps lactating)
                lactating.comps?.Find(comp => comp.GetType() == LactationExpansion.ProductionType)?.CompPostMake();
        }
    }
}
