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
        private Cast cast;
        private List<Visit> visits;
        private List<DeferredPage> deferred;
        private bool independentCast;

        private sealed class DeferredPage : IExposable
        {
            public int holder, tick, encounter;
            public List<int> slots = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref holder, "holder");
                Scribe_Values.Look(ref tick, "tick");
                Scribe_Values.Look(ref encounter, "encounter");
                Scribe_Collections.Look(ref slots, "slots", LookMode.Value);
            }

            public DeferredPage Copy() => new() { holder = holder, tick = tick, encounter = encounter, slots = new(slots) };

            public static DeferredPage From(Record record, int person, int holder)
            {
                var page = new DeferredPage
                {
                    holder = holder,
                    tick = Get<int>(record.value, "tick"),
                    encounter = Get<int>(record.value, "encounter")
                };
                for (int i = 0; i < record.People.Count; i++)
                    if (record.People[i] == person)
                        page.slots.Add(i);
                return page;
            }

            public bool Matches(object page) => Get<int>(page, "tick") == tick && Get<int>(page, "encounter") == encounter;

            public void Attach(Transfer t)
            {
                if (!PartnerAllowed(t.Resolve(holder)) || Journals[t.Id(holder)] is not { } journal)
                    return;
                var entries = Get<IList>(journal, "entries");
                int index = -1;
                for (int i = 0; i < entries.Count; i++)
                    if (Matches(entries[i]))
                    {
                        if (index >= 0)
                            return;
                        index = i;
                    }
                if (index < 0)
                    return;
                int position = 0;
                entries[index] = Record.Copy((IExposable)entries[index], other =>
                    slots.Contains(position++) && other == null ? t.pawn : other);
            }
        }

        internal void Duplicated()
        {
            deferred = null;
            independentCast = false;
        }

        internal bool Borrowed(Pawn other) => originalOwner != 0 && other != null && other.thingIDNumber != originalOwner;

        private static void RememberPage(Cast session, int holder, object page, Pawn host)
        {
            var pending = new DeferredPage { holder = holder, tick = Get<int>(page, "tick"), encounter = Get<int>(page, "encounter") };
            int position = 0;
            Record.Copy((IExposable)page, other =>
            {
                if (other == host)
                    pending.slots.Add(position);
                position++;
                return other;
            });
            if (pending.slots.Count > 0)
                session.pages.Add(pending);
        }

        private void CaptureCast(Hediff_RemoteStack remote, ShameAndDesireMemory previous)
        {
            if (previous?.deferred != null)
                deferred = previous.deferred.ConvertAll(page => page.Copy());
            if (HostMemory(remote)?.cast is { } session)
            {
                owner = originalOwner = session.caster;
                independentCast = session.independent;
                RemapContacts(new Transfer(remote.pawn, null, session));
                session.personal?.Return(this, remote.pawn);
                foreach (var page in session.personalPages)
                {
                    var records = journal.Where(record => record.value != null && page.Matches(record.value)).Take(2).ToList();
                    if (records.Count == 1)
                        foreach (int slot in page.slots)
                            if (slot < records[0].People.Count && records[0].People[slot] == owner)
                                records[0].People[slot] = remote.pawn.thingIDNumber;
                }
                foreach (var page in session.pages)
                    if (deferred == null || !deferred.Any(saved => saved.holder == page.holder && saved.tick == page.tick
                        && saved.encounter == page.encounter && saved.slots.SequenceEqual(page.slots)))
                        (deferred ??= new()).Add(page.Copy());
            }
            else if (previous != null)
            {
                originalOwner = previous.originalOwner != 0 ? previous.originalOwner : previous.owner;
                independentCast = previous.independentCast;
            }
        }

        private sealed class Cast : IExposable
        {
            public int caster, started;
            public bool independent, returned;
            public Contact personal;
            public List<DeferredPage> personalPages = new();
            public List<DeferredPage> pages = new();
            public HashSet<int> hostScenes = new(), casterScenes = new();
            public HashSet<string> retained = new();
            public List<Contact> contacts = new();
            public HashSet<object> before = new();
            private HashSet<string> anchors = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref caster, "caster");
                Scribe_Values.Look(ref independent, "independent");
                Scribe_Values.Look(ref returned, "returned");
                Scribe_Deep.Look(ref personal, "personal");
                Scribe_Collections.Look(ref personalPages, "personalPages", LookMode.Deep);
                if (Scribe.mode != LoadSaveMode.Saving || pages.Count > 0)
                    Scribe_Collections.Look(ref pages, "returnPages", LookMode.Deep);
                pages ??= new();
                Scribe_Values.Look(ref started, "started");
                Scribe_Collections.Look(ref hostScenes, "hostScenes", LookMode.Value);
                Scribe_Collections.Look(ref casterScenes, "casterScenes", LookMode.Value);
                Scribe_Collections.Look(ref retained, "retained", LookMode.Value);
                Scribe_Collections.Look(ref contacts, "contacts", LookMode.Deep);
                if (Scribe.mode == LoadSaveMode.Saving)
                    IndexBoundary(true);
                Scribe_Collections.Look(ref anchors, "anchors", LookMode.Value);
                if (Scribe.mode == LoadSaveMode.PostLoadInit && anchors?.Count > 0)
                    IndexBoundary(false);
            }

            private void IndexBoundary(bool saving)
            {
                try
                {
                    if (saving)
                    {
                        anchors.Clear();
                        if (before.Count == 0)
                            return;
                    }
                    VisitBoundary(saving);
                }
                catch (Exception ex)
                {
                    Log.WarningOnce("[Altered Carbon] Could not index simultaneous Shame & Desire memories: " + ex, 5402170);
                }
            }

            private void VisitBoundary(bool saving)
            {
                void Visit(IList records, string prefix)
                {
                    for (int i = 0; i < records.Count; i++)
                    {
                        if (saving)
                        {
                            if (before.Contains(records[i]))
                                anchors.Add(prefix + i);
                        }
                        else if (anchors.Contains(prefix + i))
                            before.Add(records[i]);
                    }
                }

                foreach (DictionaryEntry item in Journals)
                    Visit(Get<IList>(item.Value, "entries"), "j" + item.Key + ".");
                foreach (DictionaryEntry item in Logs)
                    foreach (string field in new[] { "ObserverInteractions", "ObservedInteractions" })
                        Visit(Get<IList>(item.Value, field), field + item.Key + ".");
                foreach (var holder in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                    if (holder?.needs?.mood?.thoughts?.memories?.Memories is { } thoughts)
                        Visit(thoughts, "m" + holder.thingIDNumber + ".");
            }

            public bool New(object item, int tick) => tick >= started && !before.Contains(item);

            public void MoveHolder(int source, int destination)
            {
                string prefix = source + ":";
                foreach (var key in retained.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                {
                    retained.Remove(key);
                    if (destination >= 0)
                        retained.Add(destination + ":" + key.Substring(prefix.Length));
                }
                pages.RemoveAll(page => destination < 0 && page.holder == source);
                foreach (var page in pages)
                    if (page.holder == source)
                        page.holder = destination;
                contacts.RemoveAll(contact => destination < 0 && contact.holder == source);
                foreach (var contact in contacts)
                    if (contact.holder == source)
                        contact.holder = destination;
            }

            public Cast Copy() => new()
            {
                caster = caster,
                independent = independent,
                returned = returned,
                before = new(before),
                anchors = new(anchors),
                personal = personal?.Copy(),
                personalPages = personalPages.ConvertAll(page => page.Copy()),
                pages = pages.ConvertAll(page => page.Copy()),
                started = started,
                hostScenes = new(hostScenes),
                casterScenes = new(casterScenes),
                retained = new(retained),
                contacts = contacts.ConvertAll(contact => contact.Copy())
            };
        }

        private sealed class Contact : IExposable
        {
            public int holder, tier, pair = -1, last = -1;
            public bool told;
            public List<int> counts = new(), ticks = new();
            public List<string> firsts = new();
            public List<View> views;

            public void ExposeData()
            {
                Scribe_Values.Look(ref holder, "holder");
                Scribe_Values.Look(ref tier, "tier");
                Scribe_Values.Look(ref pair, "pair", -1);
                Scribe_Values.Look(ref last, "last", -1);
                Scribe_Values.Look(ref told, "told");
                Scribe_Collections.Look(ref counts, "counts", LookMode.Value);
                Scribe_Collections.Look(ref ticks, "ticks", LookMode.Value);
                Scribe_Collections.Look(ref firsts, "firsts", LookMode.Value);
                Scribe_Collections.Look(ref views, "views", LookMode.Deep);
            }

            public Contact Copy()
            {
                var copy = (Contact)MemberwiseClone();
                copy.counts = new(counts);
                copy.ticks = new(ticks);
                copy.firsts = new(firsts);
                copy.views = views?.ConvertAll(item => CopyListHelper.Clone(item));
                return copy;
            }

            public void Read(object data, int id)
            {
                int index = Get<List<int>>(data, "pairOther").IndexOf(id);
                if (index >= 0)
                {
                    tier = Get<List<int>>(data, "pairTier")[index];
                    pair = Get<List<int>>(data, "pairTick")[index];
                }
                index = Get<List<int>>(data, "withOther").IndexOf(id);
                if (index >= 0)
                {
                    told = Get<List<bool>>(data, "withTold")[index];
                    last = Get<List<int>>(data, "withTick")[index];
                }
                var others = Get<List<int>>(data, "badOther");
                for (int i = 0; i < others.Count; i++)
                    if (others[i] == id)
                    {
                        counts.Add(Get<List<int>>(data, "badCount")[i]);
                        ticks.Add(Get<List<int>>(data, "badTick")[i]);
                    }
                string suffix = ":" + id;
                firsts = Get<List<string>>(data, "firsts").FindAll(key => key.EndsWith(suffix, StringComparison.Ordinal));
                var known = data is ShameAndDesireMemory memory ? memory.views : CaptureViews(data);
                views = known?.FindAll(view => view.other == id);
            }

            public bool Empty => pair < 0 && last < 0 && counts.Count == 0 && firsts.Count == 0 && !(views?.Count > 0);

            public void Return(object data, Pawn host)
            {
                int id = host.thingIDNumber;
                if (pair >= 0)
                {
                    Get<List<int>>(data, "pairOther").Add(id);
                    Get<List<int>>(data, "pairTier").Add(tier);
                    Get<List<int>>(data, "pairTick").Add(pair);
                }
                if (last >= 0)
                {
                    Get<List<int>>(data, "withOther").Add(id);
                    Get<List<bool>>(data, "withTold").Add(told);
                    Get<List<int>>(data, "withTick").Add(last);
                }
                Get<List<int>>(data, "badOther").AddRange(Enumerable.Repeat(id, counts.Count));
                Get<List<int>>(data, "badCount").AddRange(counts);
                Get<List<int>>(data, "badTick").AddRange(ticks);
                Get<List<string>>(data, "firsts").AddRange(firsts);
                if (views?.Count > 0)
                {
                    if (data is ShameAndDesireMemory memory)
                        (memory.views ??= new()).AddRange(views.ConvertAll(view => CopyListHelper.Clone(view)));
                    else
                        AddViews(data, views, _ => host);
                }
            }
        }

        private static IEnumerable<object> Profiles()
        {
            foreach (var group in new[] { "All", "Resting" })
                foreach (object data in (IEnumerable)Property(Component, group))
                    if (data != null)
                        yield return data;
            if (Property(Component, "Instance") is { } component)
                foreach (object data in Get<IDictionary>(component, "guests").Values)
                    if (data != null)
                        yield return data;
        }

        private static ShameAndDesireMemory HostMemory(Hediff_RemoteStack remote) =>
            remote?.originalPawnData?.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>()
                .FirstOrDefault()?.memories as ShameAndDesireMemory;

        internal static bool? CastWitness(Hediff_RemoteStack remote, int encounter)
        {
            var session = HostMemory(remote)?.cast;
            if (session?.casterScenes.Contains(encounter) == true)
                return true;
            return session?.hostScenes.Contains(encounter) == true ? false : null;
        }

        private static void InitializeProfile(ShameAndDesireCompatibilityEntry entry)
        {
            if (entry.HasProfile)
                return;
            bool duplicate = entry.duplicate;
            entry.ClearForEmptySleeve();
            entry.duplicate = duplicate;
        }

        internal static void BeginCast(Hediff_RemoteStack remote, NeuralData incoming, ShameAndDesireCompatibilityEntry entry)
        {
            if (remote.originalPawnData == null || remote.originalPawnData == incoming || HostMemory(remote)?.cast != null)
                return;

            var host = remote.pawn;
            var caster = (remote.Source as Hediff_NeuralStack)?.pawn;
            var mind = entry.memories as ShameAndDesireMemory;
            int id = caster?.thingIDNumber ?? incoming.PawnID;
            if (caster == null && mind != null)
                id = mind.originalOwner != 0 ? mind.originalOwner : mind.owner;
            if ((entry.duplicate || id <= 0 || id == host.thingIDNumber) && remote.sourceStack != null)
                id = remote.sourceStack.thingIDNumber;
            if (id <= 0 || id == host.thingIDNumber || !host.IsEmptySleeve() && !Eligible(host))
                return;

            if (HostMemory(remote) is not { } saved)
            {
                var original = remote.originalPawnData.ModCompatibilityEntries.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
                Capture(original, host, savingHost: true);
                if (original?.memories is not ShameAndDesireMemory backup)
                    return;
                saved = backup;
            }
            if (mind == null)
            {
                InitializeProfile(entry);
                mind = Blank(id);
                entry.memories = mind;
            }
            var session = new Cast { caster = id, started = Now, independent = entry.duplicate && remote.sourceStack != null };
            var reserve = new Transfer(host.thingIDNumber, host, false, clearing: true);
            var encounters = Get<IDictionary>(SD("Encounters"), "byId");
            var saw = SD("Knowing").GetMethod("Saw");
            foreach (int key in encounters.Keys)
            {
                if ((bool)saw.Invoke(null, new object[] { host, key }))
                    session.hostScenes.Add(key);
                if (caster != null && (bool)saw.Invoke(null, new object[] { caster, key }))
                    session.casterScenes.Add(key);
            }
            var personal = new Contact { holder = id };
            personal.Read(mind, reserve.source);
            if (!personal.Empty)
                session.personal = personal;
            foreach (var row in mind.journal)
            {
                if (row.value == null || !row.Mentions(reserve.source))
                    continue;
                session.personalPages.Add(DeferredPage.From(row, reserve.source, id));
            }
            saved.cast = session;
            foreach (var data in Profiles())
            {
                var holder = Get<Pawn>(data, "pawn");
                if (holder == null || holder == host || holder.thingIDNumber == id)
                    continue;
                int who = holder.thingIDNumber;
                ReserveContact(data, reserve, session, who);
            }
            foreach (DictionaryEntry item in Journals)
                foreach (object story in Get<IList>(item.Value, "entries"))
                    if (Get<int>(story, "tick") == Now)
                        session.before.Add(story);
            foreach (DictionaryEntry item in Logs)
                foreach (string field in new[] { "ObserverInteractions", "ObservedInteractions" })
                    foreach (object row in Get<IList>(item.Value, field))
                        if (Get<int>(row, "GameTick") == Now)
                            session.before.Add(row);
            foreach (var thought in SocialThoughts(host))
                session.before.Add(thought);
        }

        private sealed class Visit : IExposable
        {
            public int host, caster, started;
            public Contact history;
            public HashSet<string> retained = new();
            public HashSet<string> before = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref host, "host");
                Scribe_Values.Look(ref caster, "caster");
                Scribe_Values.Look(ref started, "started");
                Scribe_Deep.Look(ref history, "history");
                Scribe_Collections.Look(ref retained, "retained", LookMode.Value);
                Scribe_Collections.Look(ref before, "before", LookMode.Value);
            }

            public Visit Copy() => new()
            {
                host = host,
                caster = caster,
                started = started,
                history = history?.Copy(),
                retained = new(retained),
                before = new(before)
            };

            public bool Matches(int id, Cast session) => host == id && caster == session.caster && started == session.started;

            public bool During(Record record, string key, string field) =>
                record?.value != null && record.Mentions(host) && !before.Contains(key) && Get<int>(record.value, field) >= started;

            public static void Boundary(Pawn holder, Cast session, HashSet<string> before, bool saving)
            {
                void Index(IList list, string key)
                {
                    if (list == null)
                        return;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (saving)
                        {
                            if (session.before.Contains(list[i]))
                                before.Add(key + i);
                        }
                        else if (before == null || before.Contains(key + i))
                            session.before.Add(list[i]);
                    }
                }

                int id = holder.thingIDNumber;
                if (Journals[id] is { } book)
                    Index(Get<IList>(book, "entries"), "j");
                if (Logs[id] is { } log)
                {
                    Index(Get<IList>(log, "ObserverInteractions"), "r");
                    Index(Get<IList>(log, "ObservedInteractions"), "d");
                }
                Index(holder.needs?.mood?.thoughts?.memories?.Memories, "m");
            }
        }

        private static IEnumerable<(Pawn host, Cast session)> OtherCasts(Pawn holder)
        {
            foreach (var host in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                if (host != null && host != holder && !host.Discarded && host.HasRemoteStack(out var remote)
                    && remote.Needlecasted && HostMemory(remote)?.cast is { returned: false } session
                    && session.caster != holder.thingIDNumber)
                    yield return (host, session);
        }

        private void CaptureVisits(Pawn pawn)
        {
            foreach (var (host, session) in OtherCasts(pawn))
            {
                int id = pawn.thingIDNumber;
                string prefix = id + ":";
                var visit = new Visit
                {
                    host = host.thingIDNumber,
                    caster = session.caster,
                    started = session.started,
                    history = session.contacts.Find(row => row.holder == id)?.Copy()
                };
                foreach (var key in session.retained)
                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                        visit.retained.Add(key.Substring(prefix.Length));
                Visit.Boundary(pawn, session, visit.before, true);
                (visits ??= new()).Add(visit);
            }
        }

        private void RestoreVisits(Pawn pawn, object data)
        {
            foreach (var (host, session) in OtherCasts(pawn))
            {
                int id = pawn.thingIDNumber;
                session.MoveHolder(id, -1);
                var visit = visits?.Find(row => row.Matches(host.thingIDNumber, session));
                Visit.Boundary(pawn, session, visit?.before, false);
                if (visit == null)
                {
                    ReserveContact(data, new Transfer(host.thingIDNumber, host, false, clearing: true), session, id);
                    continue;
                }
                if (visit.history != null)
                {
                    var history = visit.history.Copy();
                    history.holder = id;
                    session.contacts.Add(history);
                }
                foreach (var key in visit.retained)
                    session.retained.Add(id + ":" + key);
            }
        }

        private static void ReserveContact(object data, Transfer reserve, Cast session, int who)
        {
            var contact = new Contact { holder = who };
            contact.Read(data, reserve.source);
            if (!contact.Empty)
            {
                session.contacts.Add(contact);
                ReconcilePartners(data, reserve.Redirect, who, reserve.source);
                RemapViews(data, reserve);
            }
            RememberTargets(data, reserve.pawn, session, who);
        }

        private static void RememberTargets(object data, Pawn host, Cast session, int who)
        {
            void Protect(string key, bool condition)
            {
                if (condition)
                    session.retained.Add(who + ":" + key);
            }

            var active = Get<object>(data, "active");
            if (active != null)
            {
                Protect("target", Get<Pawn>(active, "target") == host);
                if (active.GetType().Name == "Fixation_Step")
                    Protect("countedWith", Get<List<int>>(active, "countedWith").Contains(host.thingIDNumber));
            }
            Protect("missedLover", Get<Pawn>(data, "missedLover") == host);
            Protect("pending", Get<Pawn>(data, "pendingTalkWith") == host || Get<Pawn>(data, "pendingTalkAbout") == host);
            foreach (var talk in Get<IList>(data, "talksLater"))
                Protect(TalkKey(talk), Get<Pawn>(talk, "to") == host || Get<Pawn>(talk, "about") == host);
            foreach (var state in Get<IList>(data, "ladders"))
            {
                string key = Get<Def>(state, "def")?.defName;
                Protect(key + ".courting", Get<Pawn>(state, "courting") == host);
                foreach (string field in new[] { "won", "progressWith" })
                    Protect(key + "." + field, Get<List<int>>(state, field).Contains(host.thingIDNumber));
            }
        }

        private static string TalkKey(object talk) => "talk." + Get<int>(talk, "encounter") + "." + Get<int>(talk, "until");

        private static IEnumerable<Thought_Memory> SocialThoughts(Pawn other)
        {
            foreach (var holder in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                if (holder != other && holder?.needs?.mood?.thoughts?.memories?.Memories is { } thoughts)
                    foreach (var thought in thoughts)
                        if (thought.otherPawn == other && ShameAndDesire_Patch.RestoreThoughts.Personal(thought))
                            yield return thought;
        }

        internal static void EndCast(Hediff_RemoteStack remote)
        {
            if (HostMemory(remote)?.cast is not { returned: false } session)
                return;
            var host = remote.pawn;
            var caster = (remote.Source as Hediff_NeuralStack)?.pawn;
            if (caster == null)
                caster = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.FirstOrDefault(p => p?.thingIDNumber == session.caster);
            if (caster != null && !PartnerAllowed(caster))
                caster = null;
            var transfer = new Transfer(host, caster, session);
            foreach (var thought in SocialThoughts(host))
                if (session.New(thought, Now - thought.age))
                    thought.otherPawn = caster;
            RemapOthers(transfer);
            session.returned = true;
        }

        private static readonly string[] SeenByMind = { "Top", "Bottom" };
        private static readonly string[] SeenOnBody = { "MyTop", "MyBottom", "MyTopAware", "MyBottomAware" };

        private static void KeepBodySightings(Transfer t, Dictionary<long, object> prior, IDictionary pairs)
        {
            foreach (long key in pairs.Keys.Cast<long>().Where(key => t.Affected((int)(key >> 32)) || t.Affected((int)key)).ToList())
                if (!prior.ContainsKey(key))
                    prior.Add(key, null);

            foreach (var pair in prior)
            {
                long key = pair.Key;
                var physical = (int)key == t.destination ? SeenByMind : SeenOnBody;
                int other = (int)key == t.destination ? (int)(key >> 32) : (int)key;
                if (!PartnerAllowed(t.Resolve(other)))
                    continue;
                var previous = pair.Value;
                var current = pairs[key];
                if (current == null)
                {
                    if (previous == null || !physical.Any(part => Get<bool>(previous, "HasSeen" + part)))
                        continue;
                    pairs[key] = current = Activator.CreateInstance(previous.GetType());
                    Set(current, "key", key);
                    Set(current, "LastTouchedTick", Now);
                }
                foreach (string part in physical)
                {
                    Set(current, "HasSeen" + part, previous != null && Get<bool>(previous, "HasSeen" + part));
                    Set(current, "LastSeen" + part, previous == null ? 0 : Get<int>(previous, "LastSeen" + part));
                }
            }
        }
    }
}
