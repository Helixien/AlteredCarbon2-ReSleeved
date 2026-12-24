using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        object ICloneable.Clone()
        {
            var copy = (ShameAndDesireMemory)MemberwiseClone();
            copy.cast = cast?.Copy();
            copy.visits = visits?.ConvertAll(visit => visit.Copy());
            copy.deferred = deferred?.ConvertAll(page => page.Copy());
            copy.progress = progress?.DetachedCopy();
            copy.views = views?.ConvertAll(item => item == null ? null : CopyListHelper.Clone(item));
            copy.active = active?.DetachedCopy();
            copy.lastEnded = lastEnded?.DetachedCopy();
            copy.firsts = firsts?.ToList();
            copy.pairOther = pairOther?.ToList();
            copy.pairTier = pairTier?.ToList();
            copy.pairTick = pairTick?.ToList();
            copy.withOther = withOther?.ToList();
            copy.withTick = withTick?.ToList();
            copy.withTold = withTold?.ToList();
            copy.badOther = badOther?.ToList();
            copy.badCount = badCount?.ToList();
            copy.badTick = badTick?.ToList();
            copy.journal = CopyRecords(journal);
            copy.talks = CopyRecords(talks);
            copy.ladders = CopyRecords(ladders);
            copy.observed = CopyRecords(observed);
            copy.observers = CopyRecords(observers);
            copy.profiles = CopyRecords(profiles);
            copy.news = news?.ConvertAll(item => item == null ? null : CopyListHelper.Clone(item));
            copy.cooldowns = cooldowns == null ? null : new Dictionary<string, int>(cooldowns);
            return copy;
        }

        private static List<Record> CopyRecords(List<Record> source) =>
            source?.ConvertAll(record => record?.DetachedCopy());

        private static List<Record> CaptureTalks(object data)
        {
            var pendingTalk = Get<object>(data, "pendingLater");
            var result = new List<Record>();
            foreach (var talk in Get<IList>(data, "talksLater"))
            {
                if (talk == null)
                    continue;
                var saved = talk;
                if (talk == pendingTalk && Get<Pawn>(talk, "to") == Get<Pawn>(data, "pendingTalkWith")
                    && Get<Def>(talk, "def") == Get<Def>(data, "pendingTalkDef"))
                {
                    saved = CopyListHelper.Clone(talk);
                    Set(saved, "about", Get<Pawn>(data, "pendingTalkAbout"));
                    Set(saved, "encounter", Get<int>(data, "pendingTalkEncounter"));
                }
                result.Add(Record.Capture(saved));
            }
            return result;
        }

        private static void RemapStored(Transfer t)
        {
            var manager = AlteredCarbonManager.Instance;
            var handled = new HashSet<NeuralData>();
            foreach (var stack in manager.StacksIndex.Values)
                UpdateStack(stack);
            foreach (var group in manager.stacksRelationships.Values)
            {
                if (group == null)
                    continue;
                UpdateStack(group.originalStack);
                foreach (var copy in group.copiedStacks)
                    UpdateStack(copy);
            }
            foreach (var pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
            {
                if (pawn == null || pawn.Discarded || pawn.IsDummyPawn())
                    continue;
                if (pawn.HasNeuralStack(out var stack))
                    Update(Get<NeuralData>(stack, "neuralData"));
                if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted)
                    Update(remote.originalPawnData);
            }

            void UpdateStack(NeuralStack stack)
            {
                if (stack != null && !stack.Destroyed)
                    Update(Get<NeuralData>(stack, "neuralData"));
            }

            void Update(NeuralData data)
            {
                if (data == null || !handled.Add(data))
                    return;
                Update(data.neuralDataRewritten);
                try
                {
                    RemapSnapshot(data, t);
                }
                catch (Exception ex)
                {
                    Log.WarningOnce("[Altered Carbon] Could not update stored Shame & Desire contacts: " + ex, 5402167);
                }
            }
        }

        private static void RemapSnapshot(NeuralData data, Transfer t)
        {
            var entry = data.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
            if (entry?.memories is not ShameAndDesireMemory saved || saved.owner == t.source || saved.originalOwner == t.source)
                return;
            Visit visit = null;
            if (t.returning != null)
            {
                visit = saved.visits?.Find(row => row.Matches(t.source, t.returning));
                if (visit == null)
                    return;
                if (t.pawn == null && !entry.duplicate)
                    for (int i = 0; i < saved.journal.Count; i++)
                    {
                        var record = saved.journal[i];
                        if (visit.During(record, "j" + i, "tick") && !t.returning.pages.Any(page => page.holder == saved.owner && page.Matches(record.value)))
                            t.returning.pages.Add(DeferredPage.From(record, t.source, saved.owner));
                    }
            }
            saved.RemapContacts(t, visit);
            if (visit != null)
            {
                visit.history?.Return(saved, t.host);
                saved.visits.Remove(visit);
                if (saved.visits.Count == 0)
                    saved.visits = null;
            }
            if (data.thoughts == null)
                return;
            for (int i = data.thoughts.Count - 1; i >= 0; i--)
            {
                var thought = data.thoughts[i];
                if (!t.Old(thought?.otherPawn) || !ShameAndDesire_Patch.RestoreThoughts.Personal(thought)
                    || visit?.before.Contains("m" + i) == true)
                    continue;
                if (t.clearing)
                    data.thoughts.RemoveAt(i);
                else
                    thought.otherPawn = t.pawn;
            }
        }

        private void RemapContacts(Transfer t, Visit visit = null)
        {
            bool Keep(string key) => visit?.retained.Contains(key) == true;

            if (deferred != null && visit == null)
            {
                deferred.RemoveAll(page => t.clearing && page.holder == t.source);
                foreach (var page in deferred)
                    page.holder = t.Redirect(page.holder);
            }
            if (t.returning == null)
                cast?.MoveHolder(t.source, t.Redirect(t.source));
            ReconcilePartners(this, t.Redirect, owner, t.source);
            if (views != null)
            {
                views.RemoveAll(view => view == null || t.clearing && view.other == t.source);
                foreach (var view in views)
                    view.other = t.Redirect(view.other);
            }

            if (active != null)
            {
                if (t.clearing && active.Mentions(t.source))
                    active = null;
                else
                {
                    if (!Keep("target"))
                        active.Remap(t);
                    if (active.value?.GetType().Name == "Fixation_Step" && !Keep("countedWith"))
                        RemapIds(Get<List<int>>(active.value, "countedWith"), t.Redirect, owner, t.source);
                }
            }
            foreach (var state in ladders)
            {
                string key = visit == null || state.value == null ? null : Get<Def>(state.value, "def")?.defName;
                if (!Keep(key + ".courting"))
                    state.Remap(t);
                if (state.value == null)
                    continue;
                if (!Keep(key + ".won"))
                    RemapIds(Get<List<int>>(state.value, "won"), t.Redirect, owner, t.source);
                if (!Keep(key + ".progressWith"))
                    RemapIds(Get<List<int>>(state.value, "progressWith"), t.Redirect, owner, t.source);
            }

            if (visit == null)
            {
                foreach (var page in journal)
                    page.Remap(t);
                foreach (var list in new[] { talks, observed, observers })
                {
                    if (t.clearing)
                        list.RemoveAll(record => record.Mentions(t.source));
                    else
                        foreach (var record in list)
                            record.Remap(t);
                }
            }
            else
            {
                foreach (var talk in talks)
                    if (talk.value != null && !Keep(TalkKey(talk.value)))
                        talk.Remap(t);
                ReturnRecords(journal, "j", "tick");
                ReturnRecords(observed, "r", "GameTick");
                ReturnRecords(observers, "d", "GameTick");

                void ReturnRecords(List<Record> records, string prefix, string field)
                {
                    for (int i = 0; i < records.Count; i++)
                    {
                        var record = records[i];
                        if (visit.During(record, prefix + i, field))
                            record.Remap(t);
                    }
                }
            }
            RemapSightings(t, visit != null);
            RemapNews(t);
        }

        private void RemapSightings(Transfer t, bool returningVisitor)
        {
            for (int i = profiles.Count - 1; i >= 0; i--)
            {
                var record = profiles[i];
                int a = t.Redirect((int)(record.pairKey >> 32)), b = t.Redirect((int)record.pairKey);
                long key = ((long)a << 32) | (uint)b;
                if (a < 0 || b < 0 || a == b)
                    profiles.RemoveAt(i);
                else if (!returningVisitor)
                    record.pairKey = key;
                else if (record.pairKey != key && record.value != null)
                {
                    var mental = a == t.destination ? SeenByMind : SeenOnBody;
                    var target = profiles.Find(row => row.pairKey == key && row.value != null);
                    foreach (string part in mental)
                    {
                        if (!Get<bool>(record.value, "HasSeen" + part))
                            continue;
                        if (target == null)
                        {
                            target = new Record { pairKey = key, value = (IExposable)Activator.CreateInstance(record.value.GetType()) };
                            profiles.Add(target);
                        }
                        int tick = Get<int>(record.value, "LastSeen" + part);
                        Set(target.value, "HasSeen" + part, true);
                        Set(target.value, "LastSeen" + part, Math.Max(tick, Get<int>(target.value, "LastSeen" + part)));
                        Set(target.value, "LastTouchedTick", Math.Max(tick, Get<int>(target.value, "LastTouchedTick")));
                        Set(record.value, "HasSeen" + part, false);
                        Set(record.value, "LastSeen" + part, 0);
                    }
                }
            }
        }

        private void RemapNews(Transfer t)
        {
            if (news != null)
            {
                news.RemoveAll(item => item == null || t.clearing &&
                    (item.witness == t.source || item.participant == t.source || item.partner == t.source));
                foreach (var item in news)
                {
                    item.witness = t.Redirect(item.witness);
                    item.participant = t.Redirect(item.participant);
                    item.partner = t.Redirect(item.partner);
                }
            }
            if (cooldowns != null)
                foreach (string key in cooldowns.Keys.Where(key => Includes(key, t.source)).ToList())
                {
                    int expiry = cooldowns[key];
                    cooldowns.Remove(key);
                    if (!t.clearing && RemapCooldown(key, t.Redirect) is string updated)
                        cooldowns[updated] = expiry;
                }
        }

        internal static void Vacate(Pawn pawn)
        {
            if (pawn == null || pawn.IsDummyPawn())
                return;
            try
            {
                if (Property(Component, "Instance") is not { } component)
                    return;
                var id = pawn.thingIDNumber;
                Get<IDictionary>(component, "byPawn").Remove(pawn);
                Get<IDictionary>(component, "guests").Remove(pawn);
                foreach (var name in new[] { "pawnData", "resting" })
                {
                    var records = Get<IList>(component, name);
                    for (int i = records.Count - 1; i >= 0; i--)
                        if (records[i] != null && Get<Pawn>(records[i], "pawn") == pawn)
                            records.RemoveAt(i);
                }

                var journals = Journals;
                if (journals.Contains(id))
                {
                    journals.Remove(id);
                    AccessTools.Method(Narrative, "Changed").Invoke(null, null);
                }
                Logs.Remove(id);
                var pairs = Pairs;
                foreach (var key in pairs.Keys.Cast<long>().Where(key => (int)(key >> 32) == id || (int)key == id).ToList())
                    pairs.Remove(key);
                if (Histories[id] is { } history)
                    foreach (var field in SeenFields)
                        Set(history, field, false);
                ClearNews(new Transfer(id, pawn, false, clearing: true));
                SD("Detection.PawnFacts").GetMethod("Forget").Invoke(null, new object[] { pawn });
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not clear the departing Shame & Desire profile: " + ex, 5402165);
            }
        }
    }
}
