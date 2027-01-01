using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static bool Interaction(Job job)
        {
            if (job?.def == null)
                return false;
            if (job.def == JobDefOf.Lovin)
                return true;
            var driver = job.def.driverClass;
            if (driver?.Namespace == "ShameAndDesire"
                || driver?.FullName is "ShameAndDesire.Exposure.JobDriver_Watch" or "ShameAndDesire.Exposure.JobDriver_ShowOff"
                    or "ShameAndDesire.HotelsBridge.JobDriver_SDWatchPrivateShow" or "ShameAndDesire.HotelsBridge.JobDriver_SDGivePrivateShow")
                return true;
            for (; driver != null; driver = driver.BaseType)
                if (driver.FullName == "rjw.JobDriver_Sex")
                    return true;
            return false;
        }

        private static bool Targets(Job job, Pawn pawn) =>
            job.targetA.Thing == pawn || job.targetB.Thing == pawn || job.targetC.Thing == pawn
            || job.targetQueueA?.Any(x => x.Thing == pawn) == true || job.targetQueueB?.Any(x => x.Thing == pawn) == true;

        private static class OutfitCache
        {
            private static readonly Type Outfit = Component?.Assembly.GetType("ShameAndDesire.OutfitSeen");
            private static readonly Type Comp = Outfit?.Assembly.GetType("ShameAndDesire.Detection.CompSD");
            private static readonly System.Reflection.MethodInfo Module = Comp?.GetMethod("Get", Type.EmptyTypes)?.MakeGenericMethod(Outfit);
            private static readonly System.Reflection.FieldInfo Watchers = Outfit == null ? null : AccessTools.Field(Outfit, "usedToIt");

            public static void Forget(Pawn wearer, Pawn pawn)
            {
                if (Watchers == null || Module == null || wearer?.AllComps?.FirstOrDefault(Comp.IsInstanceOfType) is not { } comp
                    || Module.Invoke(comp, null) is not { } module || Watchers.GetValue(module) is not HashSet<int> used)
                    return;
                if (wearer == pawn)
                    used.Clear();
                else
                    used.Remove(pawn.thingIDNumber);
            }
        }

        private static void Stop(Pawn actor, Pawn pawn)
        {
            OutfitCache.Forget(actor, pawn);
            var jobs = actor?.jobs;
            if (jobs == null)
                return;
            bool Matches(Job job) => Interaction(job) && (actor == pawn || Targets(job, pawn));
            if (jobs.jobQueue.Count > 0)
                jobs.jobQueue.RemoveAll(actor, Matches);
            if (Matches(jobs.curJob))
                jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }

        public static void CancelInteractions(Pawn pawn)
        {
            try
            {
                Stop(pawn, pawn);
                if (pawn.Map != null)
                    foreach (var other in pawn.Map.mapPawns.AllPawnsSpawned.ToList())
                        if (other != pawn)
                            Stop(other, pawn);

                CancelThemeActions(pawn.thingIDNumber);
                ForgetWitnesses(pawn.thingIDNumber);
                var closeActs = SD("CloseActs");
                var waiting = Get<List<(Pawn, Pawn, InteractionDef, int, bool)>>(closeActs, "waiting");
                waiting.RemoveAll(pair => pair.Item1 == pawn || pair.Item2 == pawn);
                if (AccessTools.Field(closeActs, "asking")?.GetValue(null) is List<(Pawn, Pawn, InteractionDef, int)> asking)
                    asking.RemoveAll(pair => pair.Item1 == pawn || pair.Item2 == pawn);
                CancelCourtEvents(pawn);
                CancelInvitations(pawn);
                CancelRemarks(pawn);
                var groupSex = SD("GroupSex");
                var groups = Get<IList>(groupSex, "groups");
                for (int i = groups.Count - 1; i >= 0; i--)
                {
                    var group = groups[i];
                    if (Get<HashSet<Pawn>>(group, "pawns").Contains(pawn))
                    {
                        Set(group, "afterwards", null);
                        Get<HashSet<Pawn>>(group, "passive").Clear();
                        Get<HashSet<Pawn>>(group, "passiveKept").Clear();
                        AccessTools.Method(groupSex, "Release").Invoke(null, new object[] { group, i });
                    }
                }

                var reactions = SD("ReactionSystem");
                var queue = Get<IList>(reactions, "waiting");
                for (int i = queue.Count - 1; i >= 0; i--)
                {
                    var item = queue[i];
                    var signal = Get<object>(item, "Item2");
                    if (Get<Pawn>(signal, "actor") == pawn || Get<Pawn>(signal, "partner") == pawn || Get<Pawn>(signal, "witness") == pawn)
                    {
                        AccessTools.Method(reactions, "Removed").Invoke(null, new[] { item });
                        queue.RemoveAt(i);
                    }
                }

                foreach (var other in (IEnumerable)Property(Component, "All"))
                {
                    if (Get<Pawn>(other, "pawn") == pawn)
                        continue;
                    if (Get<Pawn>(other, "pendingTalkWith") == pawn && Get<object>(other, "pendingLater") is { } pending && Immediate(pending))
                        ClearTalk(other);
                    var talks = Get<IList>(other, "talksLater");
                    for (int i = talks.Count - 1; i >= 0; i--)
                        if (Get<Pawn>(talks[i], "to") == pawn && Immediate(talks[i]))
                            talks.RemoveAt(i);

                    var fights = Get<IList>(other, "fights");
                    for (int i = fights.Count - 1; i >= 0; i--)
                        if (Get<Pawn>(fights[i], "rival") == pawn)
                            fights.RemoveAt(i);
                    if (Get<Pawn>(other, "steerWith") == pawn)
                        StopSteering(other);
                }

                if (Data(pawn) is { } data)
                {
                    ClearTalk(data);
                    Get<IList>(data, "talksLater").Clear();
                    Get<IList>(data, "fights").Clear();
                    StopSteering(data);
                    Set(data, "active", null);
                    Set(data, "pending", null);
                }
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not stop a Shame & Desire interaction: " + ex, 5402164);
            }
        }

        private static bool Immediate(object talk) => Get<bool>(talk, "walk")
            || !Get<bool>(talk, "later") && Get<int>(talk, "encounter") == 0;

        private static void ClearTalk(object data)
        {
            Talks.GetMethod("Clear", new[] { data.GetType() }).Invoke(null, new[] { data });
            Set(data, "pendingTalkUntil", 0);
            Set(data, "pendingTalkNextTry", 0);
        }

        private static void CancelInvitations(Pawn pawn)
        {
            var waiting = Get<List<(int encounter, int tick)>>(SD("BedJoin"), "waiting");
            if (waiting.Count > 0)
            {
                var encounters = Get<IDictionary>(SD("Encounters"), "byId");
                waiting.RemoveAll(pair => encounters[pair.encounter] is { } scene
                    && (Get<Pawn>(scene, "receiver") == pawn
                        || Get<IList>(scene, "members").Cast<object>().Any(member => Get<Pawn>(member, "pawn") == pawn)));
            }

            var weddings = SD("Weddings");
            var nights = (IList)Property(weddings, "Nights");
            for (int i = nights.Count - 1; i >= 0; i--)
            {
                var night = nights[i];
                if (Get<Pawn>(night, "first") != pawn && Get<Pawn>(night, "second") != pawn
                    && Get<Pawn>(night, "claimer") != pawn && Get<Pawn>(night, "claimed") != pawn)
                    continue;
                if (Get<bool>(night, "letterSent"))
                    AccessTools.Method(weddings, "RemoveLetter").Invoke(null, new[] { night });
                weddings.GetMethod("End").Invoke(null, new[] { night });
            }
        }

        private static void CancelRemarks(Pawn pawn)
        {
            var speech = SD("NarrativeSpeech");
            var waiting = Get<ICollection>(speech, "waiting");
            if (waiting.Count == 0)
                return;
            var queued = Get<object>(speech, "queued");
            var dequeue = waiting.GetType().GetMethod("Dequeue");
            var enqueue = waiting.GetType().GetMethod("Enqueue");
            var remove = queued.GetType().GetMethod("Remove");
            for (int i = waiting.Count; i > 0; i--)
            {
                var line = dequeue.Invoke(waiting, null);
                if (Get<Pawn>(line, "speaker") == pawn || Get<Pawn>(line, "other") == pawn)
                    remove.Invoke(queued, new[] { Get<object>(line, "moment") });
                else
                    enqueue.Invoke(waiting, new[] { line });
            }
        }

        private static void StopSteering(object data)
        {
            Set(data, "steerWith", null);
            Set(data, "steerUntil", 0);
            Set(data, "steerOnly", false);
        }
    }
}
