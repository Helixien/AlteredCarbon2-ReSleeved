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
            if (data.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault()?.memories
                is not ShameAndDesireMemory saved || saved.owner == t.source || saved.originalOwner == t.source)
                return;
            saved.RemapContacts(t);
            if (data.thoughts == null)
                return;
            for (int i = data.thoughts.Count - 1; i >= 0; i--)
            {
                var thought = data.thoughts[i];
                if (!t.Old(thought?.otherPawn) || !ShameAndDesire_Patch.RestoreThoughts.Personal(thought))
                    continue;
                if (t.clearing)
                    data.thoughts.RemoveAt(i);
                else
                    thought.otherPawn = t.pawn;
            }
        }

        private void RemapContacts(Transfer t)
        {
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
                    active.Remap(t);
                    if (active.value?.GetType().Name == "Fixation_Step")
                        RemapIds(Get<List<int>>(active.value, "countedWith"), t.Redirect, owner, t.source);
                }
            }
            foreach (var state in ladders)
            {
                state.Remap(t);
                if (state.value == null)
                    continue;
                RemapIds(Get<List<int>>(state.value, "won"), t.Redirect, owner, t.source);
                RemapIds(Get<List<int>>(state.value, "progressWith"), t.Redirect, owner, t.source);
            }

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
            for (int i = profiles.Count - 1; i >= 0; i--)
            {
                var record = profiles[i];
                int a = t.Redirect((int)(record.pairKey >> 32)), b = t.Redirect((int)record.pairKey);
                if (a < 0 || b < 0 || a == b)
                    profiles.RemoveAt(i);
                else
                    record.pairKey = ((long)a << 32) | (uint)b;
            }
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
