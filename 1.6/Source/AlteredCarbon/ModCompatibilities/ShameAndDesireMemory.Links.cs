using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static void RemapIds(List<int> ids, Transfer t)
        {
            for (int i = 0; i < ids.Count; i++)
                ids[i] = t.Id(ids[i]);
        }

        private static string First(string key, Transfer t)
        {
            int split = key.LastIndexOf(':');
            return split >= 0 && int.TryParse(key.Substring(split + 1), out var id)
                ? key.Substring(0, split + 1) + t.Id(id) : key;
        }

        private void RestoreRelationships(object data, Transfer t)
        {
            Set(data, "firsts", firsts.ConvertAll(key => First(key, t)));
            Set(data, "pairOther", pairOther.ConvertAll(t.Id));
            Set(data, "pairTier", new List<int>(pairTier));
            Set(data, "pairTick", new List<int>(pairTick));
            Set(data, "withOther", withOther.ConvertAll(t.Id));
            Set(data, "withTick", new List<int>(withTick));
            Set(data, "withTold", new List<bool>(withTold));
            Set(data, "badOther", badOther.ConvertAll(t.Id));
            Set(data, "badCount", new List<int>(badCount));
            Set(data, "badTick", new List<int>(badTick));
            Set(data, "missedLover", null);
            AccessTools.Method(SD("Missing"), "AfterLoad").Invoke(null, new[] { data });

            foreach (var record in ladders)
            {
                var saved = record.Restore(t.Resolve);
                if (saved == null || Get<Def>(saved, "def") is not { } def)
                    continue;
                var state = data.GetType().GetMethod("Ladder").Invoke(data, new object[] { def });
                foreach (var key in new[] { "won", "progressWith" })
                    Set(state, key, Get<List<int>>(saved, key).ConvertAll(t.Id));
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
                    if (page.Restore(t.Resolve) is { } story)
                        entries.Add(story);
            }
            AccessTools.Method(Narrative, "Changed").Invoke(null, null);
        }

        private static void RestoreLog(object log, string name, List<Record> records, Transfer t)
        {
            var list = Get<IList>(log, name);
            foreach (var item in records)
                if (item.Restore(t.Resolve) is { } interaction && Get<Pawn>(interaction, "Pawn") != null)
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
                if (t.copy && a != owner || t.Id(a) == t.Id(b))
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
                        Set(item, name, t.pawn);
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
                        list[i] = t.pawn;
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

        private static void RemapOthers(Transfer t)
        {
            foreach (var group in new[] { "All", "Resting" })
            {
                foreach (object data in (IEnumerable)Property(Component, group))
                {
                    if (t.Affected(Person(data, "pawn")))
                        continue;

                    foreach (string name in new[] { "pairOther", "withOther", "badOther" })
                        RemapIds(Get<List<int>>(data, name), t);
                    var firsts = Get<List<string>>(data, "firsts");
                    for (int i = 0; i < firsts.Count; i++)
                        firsts[i] = First(firsts[i], t);
                    var active = Get<object>(data, "active");
                    Replace(active, t, "target");
                    if (active?.GetType().Name == "Fixation_Step")
                        RemapIds(Get<List<int>>(active, "countedWith"), t);
                    Replace(data, t, "pendingTalkWith", "pendingTalkAbout", "missedLover");
                    foreach (var talk in Get<IList>(data, "talksLater"))
                        Replace(talk, t, "to", "about");
                    foreach (var state in Get<IList>(data, "ladders"))
                    {
                        Replace(state, t, "courting");
                        RemapIds(Get<List<int>>(state, "won"), t);
                        RemapIds(Get<List<int>>(state, "progressWith"), t);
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
                    foreach (var interaction in Get<IList>(pair.Value, name))
                        Replace(interaction, t, "Pawn", "SexPartner");
                Get<IDictionary>(pair.Value, "observerInteractionExpiry").Clear();
                Get<IDictionary>(pair.Value, "observedInteractionExpiry").Clear();
            }

            foreach (var encounter in Get<IDictionary>(SD("Encounters"), "byId").Values)
            {
                Replace(encounter, t, "receiver", "leaderThen");
                Replace(Get<List<Pawn>>(encounter, "caughtBy"), t);
                Replace(Get<List<Pawn>>(encounter, "forcedThen"), t);
                foreach (var member in Get<IList>(encounter, "members"))
                    Replace(member, t, "pawn");
                foreach (var act in Get<IList>(encounter, "acts"))
                    Replace(act, t, "initiator", "partner", "seller");
                foreach (var line in Get<IList>(encounter, "said"))
                    Replace(line, t, "by", "to");
                foreach (var viewing in Get<IList>(encounter, "viewings"))
                {
                    Replace(viewing, t, "watcher");
                    Replace(Get<List<Pawn>>(viewing, "seen"), t);
                    Replace(Get<List<Pawn>>(viewing, "noticedBy"), t);
                }
                var marks = Get<HashSet<string>>(encounter, "given");
                string prefix = t.source + ":";
                foreach (var mark in marks.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                {
                    marks.Remove(mark);
                    marks.Add(t.destination + mark.Substring(prefix.Length - 1));
                }
            }
        }
    }
}
