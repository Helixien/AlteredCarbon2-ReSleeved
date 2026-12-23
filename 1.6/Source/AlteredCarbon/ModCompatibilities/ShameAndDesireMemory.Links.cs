using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static void RemapIds(List<int> ids, Func<int, int> map, int self, int? changedId = null)
        {
            if (changedId.HasValue && !ids.Contains(changedId.Value))
                return;
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                int id = map(ids[i]);
                if (id < 0 || id == self || ids.LastIndexOf(id) > i)
                    ids.RemoveAt(i);
                else
                    ids[i] = id;
            }
        }

        private static void ReconcilePartners(object data, Func<int, int> map, int self, int? changedId = null)
        {
            var firsts = Get<List<string>>(data, "firsts");
            for (int i = firsts.Count - 1; i >= 0; i--)
            {
                string key = firsts[i];
                int split = key.LastIndexOf(':');
                if (split < 0 || !int.TryParse(key.Substring(split + 1), out var old))
                    continue;
                if (changedId.HasValue && old != changedId.Value)
                    continue;
                int id = map(old);
                string updated = key.Substring(0, split + 1) + id;
                if (id < 0 || id == self || firsts.LastIndexOf(updated) > i)
                    firsts.RemoveAt(i);
                else
                    firsts[i] = updated;
            }

            ReconcileRows("pairOther", "pairTier", "pairTick", true);
            ReconcileRows("withOther", "withTold", "withTick", true);
            ReconcileRows("badOther", "badCount", "badTick", false);

            void ReconcileRows(string people, string values, string times, bool unique)
            {
                var ids = Get<List<int>>(data, people);
                if (ids.Count == 0 || changedId.HasValue && !ids.Contains(changedId.Value))
                    return;
                var details = Get<IList>(data, values);
                var ticks = Get<List<int>>(data, times);
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    if (changedId.HasValue && ids[i] != changedId.Value)
                        continue;
                    int id = map(ids[i]);
                    if (id >= 0 && id != self)
                    {
                        int match = unique ? ids.LastIndexOf(id) : -1;
                        if (match <= i)
                        {
                            ids[i] = id;
                            continue;
                        }
                        if (ticks[i] > ticks[match])
                        {
                            ticks[match] = ticks[i];
                            details[match] = details[i];
                        }
                    }
                    ids.RemoveAt(i);
                    details.RemoveAt(i);
                    ticks.RemoveAt(i);
                }
            }
        }

        private void RestoreRelationships(object data, Transfer t)
        {
            Set(data, "firsts", new List<string>(firsts));
            Set(data, "pairOther", new List<int>(pairOther));
            Set(data, "pairTier", new List<int>(pairTier));
            Set(data, "pairTick", new List<int>(pairTick));
            Set(data, "withOther", new List<int>(withOther));
            Set(data, "withTick", new List<int>(withTick));
            Set(data, "withTold", new List<bool>(withTold));
            Set(data, "badOther", new List<int>(badOther));
            Set(data, "badCount", new List<int>(badCount));
            Set(data, "badTick", new List<int>(badTick));
            ReconcilePartners(data, t.Id, t.destination);
            Set(data, "missedLover", null);
            AccessTools.Method(SD("Missing"), "AfterLoad").Invoke(null, new[] { data });

            foreach (var record in ladders)
            {
                var saved = record.Restore(t.Resolve);
                if (saved == null || Get<Def>(saved, "def") is not { } def)
                    continue;
                var state = data.GetType().GetMethod("Ladder").Invoke(data, new object[] { def });
                foreach (var key in new[] { "won", "progressWith" })
                {
                    var ids = Get<List<int>>(saved, key);
                    RemapIds(ids, t.Id, t.destination);
                    Set(state, key, ids);
                }
                Set(state, "progressTick", Get<int>(saved, "progressTick"));
                var courting = Get<Pawn>(saved, "courting");
                if (courting != t.pawn && Allowed(courting))
                {
                    Set(state, "courting", courting);
                    Set(state, "refusals", Get<int>(saved, "refusals"));
                }
            }

            var queue = Get<IList>(data, "talksLater");
            queue.Clear();
            foreach (var record in talks)
            {
                var talk = record.Restore(t.Resolve);
                if (talk == null || Get<Def>(talk, "def") == null || Get<int>(talk, "until") <= Now
                    || Immediate(talk))
                    continue;
                var to = Get<Pawn>(talk, "to");
                var about = Get<Pawn>(talk, "about");
                if (to == t.pawn || !Allowed(to) || record.HadTarget && !Allowed(about))
                    continue;
                queue.Add(talk);
            }
            if (queue.Count > 0)
                Talks.GetMethod("Wake").Invoke(null, new[] { data });
        }

        private void RestoreJournal(Transfer t)
        {
            var journals = Journals;
            if (t.Move)
                journals.Remove(t.source);
            journals.Remove(t.destination);
            if (journal.Count > 0)
            {
                var book = Narrative.GetMethod("For").Invoke(null, new object[] { t.pawn });
                var entries = Get<IList>(book, "entries");
                foreach (var page in journal)
                    if (page.Restore(t.ResolvePartner) is { } story)
                        entries.Add(story);
            }
            AccessTools.Method(Narrative, "Changed").Invoke(null, null);
        }

        private static void RestoreLog(object log, string name, List<Record> records, Transfer t)
        {
            var list = Get<IList>(log, name);
            foreach (var item in records)
                if (item.Restore(t.Resolve) is { } interaction && Get<Pawn>(interaction, "Pawn") is Pawn other
                    && PartnerAllowed(other) && PartnerAllowed(Get<Pawn>(interaction, "SexPartner")))
                    list.Add(interaction);
            AccessTools.Method(log.GetType(), "RebuildRecentInteractions").Invoke(null,
                new object[] { list, Get<IList>(log, name + "Recent"), Now });
        }

        private void RestoreDetection(Transfer t)
        {
            var logs = Logs;
            if (t.Move)
                logs.Remove(t.source);
            logs.Remove(t.destination);
            if (observed.Count + observers.Count > 0)
            {
                var log = Activator.CreateInstance(SD("Detection.PawnInteractionLog"));
                Set(log, "pawn", t.pawn);
                Set(log, "LastTouchedTick", Now);
                RestoreLog(log, "ObserverInteractions", observed, t);
                RestoreLog(log, "ObservedInteractions", observers, t);
                logs[t.destination] = log;
            }
            var histories = Histories;
            var history = histories[t.destination] ?? Activator.CreateInstance(SD("Detection.PawnHistory"));
            histories[t.destination] = history;
            Set(history, "backstoryBuilt", true);
            Set(history, "initialized", true);
            Set(history, "LastTouchedTick", Now);
            for (int i = 0; i < SeenFields.Length; i++)
                Set(history, SeenFields[i], (seen & (1 << i)) != 0);

            var pairs = Pairs;
            foreach (var key in pairs.Keys.Cast<long>().Where(k => t.Affected((int)(k >> 32)) || t.Affected((int)k)).ToList())
                pairs.Remove(key);
            foreach (var record in profiles)
            {
                var profile = record.Restore(t.Resolve);
                if (profile == null)
                    continue;
                long key = record.pairKey;
                int a = (int)(key >> 32), b = (int)key;
                if (t.copy && a != owner || t.Id(a) == t.Id(b) || !PartnerAllowed(t.Resolve(a)) || !PartnerAllowed(t.Resolve(b)))
                    continue;
                key = ((long)t.Id(a) << 32) | (uint)t.Id(b);
                Set(profile, "key", key);
                pairs[key] = profile;
            }
            if (!t.temporary && t.source != t.destination)
            {
                var forget = AccessTools.Method(SD("Detection.Sightings"), "ForgetSeen");
                forget.Invoke(null, new object[] { t.pawn, true });
                forget.Invoke(null, new object[] { t.pawn, false });
            }
        }

        private static bool Replace(object item, Transfer t, params string[] names)
        {
            bool changed = false;
            if (item != null)
                foreach (string name in names)
                    if (t.Old(Get<Pawn>(item, name)))
                    {
                        Set(item, name, t.Replacement);
                        changed = true;
                    }
            return changed;
        }

        private static bool Replace(List<Pawn> list, Transfer t)
        {
            bool changed = false;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                    if (t.Old(list[i]))
                    {
                        list[i] = t.Replacement;
                        changed = true;
                    }
            return changed;
        }

        private static bool RemapStory(object story, Transfer t)
        {
            bool changed = Replace(story, t, StoryRoles);
            changed |= Replace(Get<List<Pawn>>(story, "asideObservers"), t);
            changed |= Replace(Get<List<Pawn>>(story, "asideObserveds"), t);
            if (Get<IList>(story, "steps") is { } steps)
                foreach (var step in steps)
                    changed |= RemapStory(step, t);
            if (changed)
                Reword.Invoke(story, null);
            return changed;
        }

        internal static void Displace(Pawn pawn)
        {
            try
            {
                RemapOthers(new Transfer(pawn.thingIDNumber, pawn, false, clearing: true));
                ShameAndDesire_Patch.RestoreThoughts.ForgetOccupant(pawn);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not detach Shame & Desire relationships: " + ex, 5402166);
            }
        }

        private static void RemapOthers(Transfer t)
        {
            foreach (var group in new[] { "All", "Resting" })
            {
                foreach (object data in (IEnumerable)Property(Component, group))
                {
                    var holder = Get<Pawn>(data, "pawn");
                    if (holder == null || t.Affected(holder.thingIDNumber))
                        continue;

                    RemapViews(data, t);
                    ReconcilePartners(data, t.Redirect, holder.thingIDNumber, t.source);
                    var active = Get<object>(data, "active");
                    if (Replace(active, t, "target") && (t.clearing || !ValidTarget(active, holder, t.pawn)))
                    {
                        Set(data, "active", null);
                        SD("FixationMoments").GetMethod("ClearStage").Invoke(null, new object[] { holder });
                    }
                    else if (active?.GetType().Name == "Fixation_Step")
                        RemapIds(Get<List<int>>(active, "countedWith"), t.Redirect, holder.thingIDNumber, t.source);

                    if (Replace(data, t, "missedLover") && !t.clearing && !LovePartnerRelationUtility.LovePartnerRelationExists(holder, t.pawn))
                        Set(data, "missedLover", null);
                    if (Replace(data, t, "pendingTalkWith", "pendingTalkAbout") && t.clearing)
                        ClearTalk(data);
                    var waiting = Get<IList>(data, "talksLater");
                    for (int i = waiting.Count - 1; i >= 0; i--)
                        if (Replace(waiting[i], t, "to", "about") && t.clearing)
                            waiting.RemoveAt(i);

                    foreach (var state in Get<IList>(data, "ladders"))
                    {
                        if (Replace(state, t, "courting") && t.clearing)
                            Set(state, "refusals", 0);
                        RemapIds(Get<List<int>>(state, "won"), t.Redirect, holder.thingIDNumber, t.source);
                        RemapIds(Get<List<int>>(state, "progressWith"), t.Redirect, holder.thingIDNumber, t.source);
                    }
                }
            }

            foreach (DictionaryEntry pair in Journals)
                if (!t.Affected((int)pair.Key) && pair.Value != null)
                    foreach (object story in Get<IList>(pair.Value, "entries"))
                        RemapStory(story, t);

            foreach (DictionaryEntry pair in Logs)
            {
                if (t.Affected((int)pair.Key) || pair.Value == null)
                    continue;
                foreach (var name in new[] { "ObserverInteractions", "ObservedInteractions" })
                {
                    var list = Get<IList>(pair.Value, name);
                    bool changed = false;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (!Replace(list[i], t, "Pawn", "SexPartner"))
                            continue;
                        changed = true;
                        if (t.clearing)
                            list.RemoveAt(i);
                    }
                    if (!changed)
                        continue;
                    Get<IDictionary>(pair.Value, name == "ObserverInteractions" ? "observerInteractionExpiry" : "observedInteractionExpiry").Clear();
                    AccessTools.Method(pair.Value.GetType(), "RebuildRecentInteractions").Invoke(null,
                        new object[] { list, Get<IList>(pair.Value, name + "Recent"), Now });
                }
            }

            foreach (var encounter in Get<IDictionary>(SD("Encounters"), "byId").Values)
            {
                Replace(encounter, t, "receiver", "leaderThen");
                UpdatePeople(encounter, "caughtBy", t);
                UpdatePeople(encounter, "forcedThen", t);
                UpdateRoles(encounter, "members", t, "pawn");
                UpdateRoles(encounter, "said", t, "by", "to");
                UpdateRoles(encounter, "viewings", t, "watcher");
                foreach (var act in Get<IList>(encounter, "acts"))
                    Replace(act, t, "initiator", "partner", "seller");
                foreach (var viewing in Get<IList>(encounter, "viewings"))
                {
                    UpdatePeople(viewing, "seen", t);
                    UpdatePeople(viewing, "noticedBy", t);
                }
                var marks = Get<HashSet<string>>(encounter, "given");
                string prefix = t.source + ":";
                foreach (var mark in marks.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                {
                    marks.Remove(mark);
                    if (!t.clearing)
                        marks.Add(t.destination + mark.Substring(prefix.Length - 1));
                }
            }
            RemapStored(t);
        }

        private static bool ValidTarget(object active, Pawn holder, Pawn target)
        {
            var def = Get<Def>(active, "def");
            return def != null && Allowed(target)
                && (!(Get<bool>(def, "targetsLover") || (bool)Property(active, "WithLover"))
                    || LovePartnerRelationUtility.LovePartnerRelationExists(holder, target));
        }

        private static void UpdatePeople(object item, string name, Transfer t)
        {
            var people = Get<List<Pawn>>(item, name);
            if (t.clearing)
                people?.RemoveAll(t.Old);
            else
                Replace(people, t);
        }

        private static void UpdateRoles(object item, string name, Transfer t, params string[] roles)
        {
            var list = Get<IList>(item, name);
            for (int i = list.Count - 1; i >= 0; i--)
                if (Replace(list[i], t, roles) && t.clearing)
                    list.RemoveAt(i);
        }
    }
}
