using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory : IExposable, ICloneable
    {
        private int owner, originalOwner;
        private Progress progress;
        private List<View> views;
        private Record active, lastEnded;
        private string pending;
        private int fixationCooldownUntil, nextFixationCheck, nextActionTick, lastActivityTick;
        private List<string> firsts;
        private List<int> pairOther, pairTier, pairTick, withOther, withTick, badOther, badCount, badTick;
        private List<bool> withTold;
        private List<Record> journal, talks, ladders, observed, observers, profiles;
        private int seen;
        private List<News> news;
        private Dictionary<string, int> cooldowns;

        public void ExposeData()
        {
            Scribe_Values.Look(ref owner, "owner");
            Scribe_Values.Look(ref originalOwner, "originalOwner");
            Scribe_Deep.Look(ref cast, "needlecast");
            if (visits != null || Scribe.mode != LoadSaveMode.Saving)
                Scribe_Collections.Look(ref visits, "visitingMinds", LookMode.Deep);
            Scribe_Values.Look(ref independentCast, "independentCast");
            Scribe_Collections.Look(ref deferred, "castPages", LookMode.Deep);
            if (Scribe.mode != LoadSaveMode.Saving || deferredThoughts != null)
                Scribe_Collections.Look(ref deferredThoughts, "castThoughts", LookMode.Deep);
            Scribe_Deep.Look(ref progress, "progress");
            ExposeThemes();
            Scribe_Collections.Look(ref views, "views", LookMode.Deep);
            if (ThemeGoal.ReadLegacy() is { } legacy)
                active = legacy;
            else
                Scribe_Deep.Look(ref active, "active");
            Scribe_Deep.Look(ref lastEnded, "lastEnded");
            Scribe_Values.Look(ref pending, "pending");
            Scribe_Values.Look(ref fixationCooldownUntil, "fixationCooldownUntil");
            Scribe_Values.Look(ref nextFixationCheck, "nextFixationCheck");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick");
            Scribe_Values.Look(ref lastActivityTick, "lastActivityTick");
            Scribe_Collections.Look(ref firsts, "firsts", LookMode.Value);
            Scribe_Collections.Look(ref pairOther, "pairOther", LookMode.Value);
            Scribe_Collections.Look(ref pairTier, "pairTier", LookMode.Value);
            Scribe_Collections.Look(ref pairTick, "pairTick", LookMode.Value);
            Scribe_Collections.Look(ref withOther, "withOther", LookMode.Value);
            Scribe_Collections.Look(ref withTick, "withTick", LookMode.Value);
            Scribe_Collections.Look(ref withTold, "withTold", LookMode.Value);
            Scribe_Collections.Look(ref badOther, "badOther", LookMode.Value);
            Scribe_Collections.Look(ref badCount, "badCount", LookMode.Value);
            Scribe_Collections.Look(ref badTick, "badTick", LookMode.Value);
            Scribe_Collections.Look(ref journal, "journal", LookMode.Deep);
            Scribe_Collections.Look(ref talks, "talks", LookMode.Deep);
            Scribe_Collections.Look(ref ladders, "ladders", LookMode.Deep);
            Scribe_Collections.Look(ref observed, "observed", LookMode.Deep);
            Scribe_Collections.Look(ref observers, "observers", LookMode.Deep);
            Scribe_Collections.Look(ref profiles, "profiles", LookMode.Deep);
            Scribe_Values.Look(ref seen, "seen");
            if (Scribe.mode == LoadSaveMode.Saving)
                news?.RemoveAll(item => item == null || !item.Current);
            Scribe_Collections.Look(ref news, "news", LookMode.Deep);
            Scribe_Collections.Look(ref cooldowns, "cooldowns", LookMode.Value, LookMode.Value);
        }

        internal static Type SD(string name) => AccessTools.TypeByName("ShameAndDesire." + name);
        private static readonly Type Component = SD("SDGameComponent");
        private static readonly Type Narrative = SD("NarrativeState");
        private static readonly Type Detection = SD("Detection.PawnInteractionManager");
        private static readonly Type Talks = SD("SDTalks");
        private static readonly Type Knows = SD("SDKnows");
        private static readonly Type Gate = SD("SDGate");
        private static readonly Dictionary<(Type, string), FieldInfo> fields = new();

        internal static FieldInfo Field(object obj, string name)
        {
            Type type = obj as Type ?? obj.GetType();
            if (!fields.TryGetValue((type, name), out var field))
                fields[(type, name)] = field = AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
            return field;
        }

        internal static T Get<T>(object obj, string name) => (T)Field(obj, name).GetValue(obj is Type ? null : obj);
        private static void Set(object obj, string name, object value) => Field(obj, name).SetValue(obj, value);
        internal static object Property(object obj, string name) =>
            AccessTools.Property(obj as Type ?? obj.GetType(), name).GetValue(obj is Type ? null : obj);
        private static IDictionary Journals => (IDictionary)Property(Narrative, "Journals");
        private static IDictionary Logs => (IDictionary)Property(Detection, "InteractionLogs");
        private static IDictionary Pairs => (IDictionary)Property(Detection, "InteractionProfiles");
        private static IDictionary Histories => (IDictionary)Property(Detection, "PawnHistories");
        private static object Data(Pawn pawn) => Component.GetMethod("Held").Invoke(null, new object[] { pawn });
        internal static bool Eligible(Pawn pawn) => Allowed(pawn);
        private static bool Allowed(Pawn pawn) => pawn != null && !pawn.Discarded && (bool)Gate.GetMethod("Allowed").Invoke(null, new object[] { pawn });
        internal static bool PartnerAllowed(Pawn pawn) => pawn == null || !pawn.Discarded
            && (bool)Gate.GetMethod("PartnerAllowed").Invoke(null, new object[] { pawn });
        private static int Now => Find.TickManager.TicksGame;

        private sealed class Record : IExposable
        {
            public IExposable value;
            public long pairKey;
            private List<int> people = new();

            public void ExposeData()
            {
                Scribe_Deep.Look(ref value, "value");
                Scribe_Values.Look(ref pairKey, "pairKey");
                Scribe_Collections.Look(ref people, "people", LookMode.Value);
            }

            public static Record Capture(object source)
            {
                if (source == null)
                    return null;
                var record = new Record();
                record.value = Copy((IExposable)source, pawn =>
                {
                    record.people.Add(pawn?.thingIDNumber ?? -1);
                    return null;
                });
                return record;
            }

            public object Restore(Func<int, Pawn> resolve)
            {
                if (value is ThemeGoal goal)
                    return goal.Restore(people, resolve);
                int index = 0;
                return value == null ? null : Copy(value, _ => resolve(people[index++]));
            }

            public static IExposable Copy(IExposable source, Func<Pawn, Pawn> map)
            {
                var copy = CopyListHelper.Clone(source);
                if (source is ThemeGoal)
                    return copy;
                switch (source.GetType().Name)
                {
                    case "NarrativeEntry":
                        foreach (var name in StoryRoles)
                            Set(copy, name, map(Get<Pawn>(source, name)));
                        foreach (var name in new[] { "asideObservers", "asideObserveds" })
                            if (Get<List<Pawn>>(source, name) is { } people)
                                Set(copy, name, people.ConvertAll(p => map(p)));
                        foreach (var name in StoryLists)
                            if (Get<IList>(source, name) is { } items)
                                Set(copy, name, Activator.CreateInstance(items.GetType(), items));
                        if (Get<Dictionary<string, string>>(source, "slots") is { } slots)
                            Set(copy, "slots", new Dictionary<string, string>(slots));
                        if (Get<IList>(source, "steps") is { } steps)
                        {
                            var list = (IList)Activator.CreateInstance(steps.GetType());
                            foreach (IExposable step in steps)
                                if (step != null)
                                    list.Add(Copy(step, map));
                            Set(copy, "steps", list);
                        }
                        if (Get<object>(source, "facts") is { } facts)
                            Set(copy, "facts", CopyListHelper.Clone(facts));
                        Reword.Invoke(copy, null);
                        break;
                    case "TalkLater":
                        Set(copy, "to", map(Get<Pawn>(source, "to")));
                        Set(copy, "about", map(Get<Pawn>(source, "about")));
                        break;
                    case "PawnInteraction":
                        Set(copy, "Pawn", map(Get<Pawn>(source, "Pawn")));
                        Set(copy, "SexPartner", map(Get<Pawn>(source, "SexPartner")));
                        break;
                    case "LadderState":
                        Set(copy, "courting", map(Get<Pawn>(source, "courting")));
                        foreach (var name in new[] { "won", "progressWith", "times", "tasted" })
                        {
                            var original = Get<IList>(source, name);
                            Set(copy, name, Activator.CreateInstance(original.GetType(), original));
                        }
                        break;
                    case "PawnInteractionProfile":
                    case "EndedFixation":
                        break;
                    default:
                        Set(copy, "pawn", map(Get<Pawn>(source, "pawn")));
                        Set(copy, "target", map(Get<Pawn>(source, "target")));
                        if (source.GetType().Name == "Fixation_Step")
                        {
                            Set(copy, "acting", -1);
                            Set(copy, "countedWith", new List<int>(Get<List<int>>(source, "countedWith")));
                        }
                        break;
                }
                return copy;
            }

            public Record DetachedCopy() => new()
            {
                value = value == null ? null : Copy(value, _ => null),
                people = new List<int>(people),
                pairKey = pairKey
            };

            public List<int> People => people;
            public bool Mentions(int id) => people.Contains(id);

            public void Remap(Transfer t)
            {
                for (int i = 0; i < people.Count; i++)
                    people[i] = t.Redirect(people[i]);
            }

            public bool HadTarget => people.Count > 1 && people[1] >= 0;
        }

        private static readonly string[] StoryRoles = { "thinker", "observer", "observed", "third", "saidBy", "saidTo", "actBy", "actTo" };
        private static readonly string[] StoryLists = { "pieces", "headArgs", "detailArgs", "said", "saidExtras", "actExtras", "asides" };
        private static readonly MethodInfo Reword = AccessTools.Method(SD("NarrativeEntry"), "Reword");
        private static readonly string[] SeenFields = { "hasSeenBreasts", "hasSeenFemaleBottom", "hasSeenMaleBottom", "hasSeenFutaBottom" };

        private static List<Record> Records(object source, string field)
        {
            return source == null ? new() : Get<IList>(source, field).Cast<object>().Where(x => x != null).Select(Record.Capture).ToList();
        }

        internal static void RecoverArchive(ShameAndDesireCompatibilityEntry entry, int id, Pawn source)
        {
            try
            {
                if (source == null || !source.Dead || source.thingIDNumber != id)
                    source = ((IEnumerable)Property(Component, "Resting")).Cast<object>()
                        .Where(row => row != null).Select(row => Get<Pawn>(row, "pawn"))
                        .FirstOrDefault(pawn => pawn?.thingIDNumber == id);
                if (source == null || !source.Dead || source.IsDummyPawn() || source.IsEmptySleeve())
                    return;
                CaptureProfile(entry, source);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not recover the archived Shame & Desire profile: " + ex, 5402171);
            }
        }

        private static ShameAndDesireMemory Snapshot(int id, object data)
        {
            return new ShameAndDesireMemory
            {
                owner = id,
                progress = Progress.Capture(data),
                views = CaptureViews(data),
                active = ThemeGoal.Capture(Get<object>(data, "active")),
                lastEnded = Record.Capture(Get<object>(data, "lastEnded")),
                pending = Get<Def>(data, "pending")?.defName,
                fixationCooldownUntil = Get<int>(data, "fixationCooldownUntil"),
                nextFixationCheck = Get<int>(data, "nextFixationCheck"),
                nextActionTick = Get<int>(data, "nextActionTick"),
                lastActivityTick = Get<int>(data, "lastActivityTick"),
                firsts = new(Get<List<string>>(data, "firsts")),
                pairOther = new(Get<List<int>>(data, "pairOther")),
                pairTier = new(Get<List<int>>(data, "pairTier")),
                pairTick = new(Get<List<int>>(data, "pairTick")),
                withOther = new(Get<List<int>>(data, "withOther")),
                withTick = new(Get<List<int>>(data, "withTick")),
                withTold = new(Get<List<bool>>(data, "withTold")),
                badOther = new(Get<List<int>>(data, "badOther")),
                badCount = new(Get<List<int>>(data, "badCount")),
                badTick = new(Get<List<int>>(data, "badTick")),
                talks = CaptureTalks(data),
                ladders = Records(data, "ladders")
            };
        }

        private static ShameAndDesireMemory Blank(int id)
        {
            var snapshot = Snapshot(id, Activator.CreateInstance(SD("SDPawnData")));
            snapshot.journal = new();
            snapshot.observed = new();
            snapshot.observers = new();
            snapshot.profiles = new();
            snapshot.news = new();
            snapshot.cooldowns = new();
            return snapshot;
        }

        private void CaptureWorld(bool keepMissing = false)
        {
            var book = Journals[owner];
            if (!keepMissing || book != null)
                journal = Records(book, "entries");
            var log = Logs[owner];
            if (!keepMissing || log != null)
            {
                observed = Records(log, "ObserverInteractions");
                observers = Records(log, "ObservedInteractions");
            }
            CaptureNews();
            var history = Histories[owner];
            if (keepMissing && history == null)
                return;
            seen = 0;
            if (history != null)
                for (int i = 0; i < SeenFields.Length; i++)
                    if (Get<bool>(history, SeenFields[i]))
                        seen |= 1 << i;

            profiles = new();
            foreach (long key in Pairs.Keys)
                if ((int)(key >> 32) == owner || (int)key == owner)
                {
                    var profile = Record.Capture(Pairs[key]);
                    if (profile != null)
                    {
                        profile.pairKey = key;
                        profiles.Add(profile);
                    }
                }
        }

        internal static void CaptureProfile(ShameAndDesireCompatibilityEntry entry, Pawn pawn, bool installed = false)
        {
            if (entry == null || ShameAndDesire_Patch.WaitingForCast(pawn))
                return;
            var previous = entry.CaptureBackup();
            if (installed && ShameAndDesireCompatibilityEntry.ExistingProfile(pawn) == null)
            {
                entry.RefreshQuirks(pawn);
                if (entry.memories is ShameAndDesireMemory memory && memory.BelongsTo(pawn))
                    Capture(entry, pawn);
            }
            else
            {
                entry.FetchData(pawn);
                Capture(entry, pawn);
            }
            if (entry.CaptureFailed)
                entry.RollbackCapture(previous);
        }

        public static void Capture(ShameAndDesireCompatibilityEntry entry, Pawn pawn, bool savingHost = false)
        {
            if (entry == null || entry.CaptureFailed || entry.RestoreFailed || pawn == null
                || pawn.Dead && entry.memories != null || pawn.IsDummyPawn())
                return;
            try
            {
                if (!savingHost && entry.memories is ShameAndDesireMemory installed && installed.BelongsTo(pawn)
                    && !entry.duplicate && !pawn.IsEmptySleeve() && Allowed(pawn) && Data(pawn) == null)
                {
                    if (!entry.recoverAfterRemoval)
                    {
                        var updated = (ShameAndDesireMemory)installed.MemberwiseClone();
                        updated.CaptureWorld(keepMissing: true);
                        entry.memories = updated;
                    }
                    return;
                }
                if (entry.Pending)
                    return;
                int id = pawn.thingIDNumber;
                if (pawn.IsEmptySleeve())
                {
                    entry.ClearForEmptySleeve();
                    entry.memories = Blank(id);
                    return;
                }

                var data = ShameAndDesireCompatibilityEntry.ExistingProfile(pawn);
                if (data == null)
                {
                    if (!savingHost && (entry.memories != null || !Allowed(pawn)
                        || (Journals[id] == null && Logs[id] == null || !OtherCasts(pawn).Any())
                            && !HasPersonalThemeState(pawn) && !HasPact(id) && !HasCourtRecord(pawn)))
                        return;
                    data = Activator.CreateInstance(SD("SDPawnData"));
                    InitializeProfile(entry);
                }

                var snapshot = Snapshot(id, data);
                snapshot.CaptureWorld();
                var remote = ShameAndDesire_Patch.Returning;
                bool projected = !savingHost && (remote?.pawn == pawn || pawn.HasRemoteStack(out remote) && remote.Needlecasted);
                snapshot.CaptureThemes(pawn, data, entry.memories as ShameAndDesireMemory, projected ? remote : null);
                if (projected)
                    snapshot.CaptureCast(remote, entry.memories as ShameAndDesireMemory);
                snapshot.CaptureVisits(pawn);
                entry.memories = snapshot;
            }
            catch (Exception ex)
            {
                entry.CaptureFailed = true;
                Log.WarningOnce("[Altered Carbon] Could not store Shame & Desire memories: " + ex, 5402162);
            }
        }

        private sealed class Transfer
        {
            private readonly Dictionary<int, Pawn> pawns = new();
            public readonly Pawn pawn;
            public readonly int source, destination;
            public string sourceKey;
            public readonly bool copy, temporary, clearing;
            public readonly Cast returning;
            public List<DeferredThought> reconnect;
            public readonly Pawn host;
            public bool Retained(Pawn holder, string key, object item = null) =>
                returning?.retained.Contains(holder.thingIDNumber + ":" + key) == true
                && (!returning.tracksTargets || item == null || returning.before.Contains(item));

            public Transfer(Pawn host, Pawn caster, Cast session)
            {
                this.host = host;
                source = host.thingIDNumber;
                pawn = caster;
                destination = session.caster;
                temporary = true;
                returning = session;
            }

            public Pawn Replacement => clearing ? null : pawn;
            public int Redirect(int id) => id == source ? (clearing ? -1 : destination) : id;
            public bool Move => !copy && !temporary && source != destination;

            public Transfer(int source, Pawn pawn, bool copy, bool clearing = false, bool needlecast = false)
            {
                this.source = source;
                this.pawn = pawn;
                this.copy = copy;
                this.clearing = clearing;
                destination = pawn.thingIDNumber;
                temporary = needlecast || AlteredCarbonManager.Instance.suppressBodyChangeRegistration;
                if (clearing)
                    return;
                foreach (var other in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                    if (other != null && !other.Discarded)
                        pawns[other.thingIDNumber] = other;
                foreach (var pair in AlteredCarbonManager.Instance.replacedBodies)
                {
                    var current = AlteredCarbonManager.Instance.GetCurrentBody(pair.Value);
                    if (current != null && !current.Discarded)
                        pawns[pair.Key.thingIDNumber] = current;
                }
                pawns[source] = pawn;
                if (!temporary && source != destination)
                    pawns.Remove(destination);
                else
                    pawns[destination] = pawn;
            }

            public void BindSnapshot(int id) => pawns[id] = pawn;
            public Pawn Resolve(int id) => pawns.TryGetValue(id, out var other) ? other : null;
            public Pawn ResolvePartner(int id)
            {
                var other = Resolve(id);
                return PartnerAllowed(other) ? other : null;
            }

            public int Id(int id) => Resolve(id)?.thingIDNumber ?? id;
            public bool Affected(int id) => id == destination || (Move || returning != null) && id == source;
            public bool Old(Pawn other) => other?.thingIDNumber == source;
        }

        internal bool BelongsTo(Pawn pawn) => owner == pawn.thingIDNumber && !Borrowed(pawn);

        private bool HasInstalledHistory(Pawn pawn)
        {
            if (BelongsTo(pawn))
                return true;
            if (journal == null || Journals[pawn.thingIDNumber] is not { } book)
                return false;

            var entries = Get<IList>(book, "entries");
            foreach (var record in journal)
            {
                if (record?.value == null || record.People.Count == 0 || record.People[0] != owner)
                    continue;
                int tick = Get<int>(record.value, "tick");
                int encounter = Get<int>(record.value, "encounter");
                var pieces = Get<List<string>>(record.value, "pieces");
                foreach (var story in entries)
                    if (story != null && Get<Pawn>(story, "thinker") == pawn && Get<int>(story, "tick") == tick
                        && Get<int>(story, "encounter") == encounter
                        && (pieces?.Count > 0 ? Get<List<string>>(story, "pieces")?.SequenceEqual(pieces) == true : encounter != 0)
                        && (record.People.Count < 2 || record.People[1] != owner || Get<Pawn>(story, "observer") == pawn))
                        return true;
            }
            return false;
        }

        private void Adopt(Transfer transfer)
        {
            if (owner != transfer.destination)
            {
                var move = owner == transfer.source ? transfer : new Transfer(owner, transfer.pawn, false);
                owner = transfer.destination;
                RemapContacts(move);
            }
            if (themeOwner != null || preferences != null)
                themeOwner = transfer.pawn.GetUniqueLoadID();
            originalOwner = 0;
            independentCast = false;
            deferred = null;
            deferredThoughts = null;
            CaptureWorld();
        }

        internal void AfterResurrection()
        {
            active = null;
            lastActivityTick = Now;
            foreach (var ladder in ladders)
                if (ladder?.People?.Count > 0)
                    ladder.People[0] = -1;
        }

        public static void Restore(ShameAndDesireCompatibilityEntry entry, Pawn pawn, bool refresh = false, bool resuming = false,
            bool needlecast = false)
        {
            if (entry?.memories is not ShameAndDesireMemory memory || entry.RestoreFailed
                || pawn.Dead || pawn.IsDummyPawn() || pawn.IsEmptySleeve())
                return;
            try
            {
                if (!Allowed(pawn))
                    return;
                var data = Data(pawn);
                bool temporary = needlecast || AlteredCarbonManager.Instance.suppressBodyChangeRegistration;
                bool waitingForGuest = entry.Pending && !temporary && data == null;
                if (!waitingForGuest && (entry.Pending || data == null))
                    return;

                refresh = !temporary && !entry.duplicate && (refresh || resuming && memory.HasInstalledHistory(pawn));
                int source = memory.originalOwner != 0 ? memory.originalOwner : memory.owner;
                var transfer = new Transfer(refresh ? pawn.thingIDNumber : source, pawn, entry.duplicate && !memory.independentCast, needlecast: temporary);
                if (data != null && (memory.progress != null || memory.owner != transfer.destination))
                    (memory.progress ?? new Progress()).Restore(data);
                transfer.sourceKey = memory.themeOwner;
                if (data != null)
                    memory.RestorePreferences(data, pawn);
                if (transfer.Move)
                {
                    transfer.reconnect = memory.deferredThoughts;
                    RemapOthers(transfer);
                    if (memory.deferred != null)
                        foreach (var page in memory.deferred)
                            page.Attach(transfer);
                    if (transfer.reconnect != null)
                    {
                        foreach (var item in transfer.reconnect)
                            item.Attach(transfer);
                        memory.deferredThoughts = null;
                    }
                }
                transfer.BindSnapshot(memory.owner);
                if (data != null)
                {
                    memory.RestoreViews(data, transfer);
                    memory.RestoreRelationships(data, transfer);
                }
                if (!refresh || Journals[transfer.destination] == null)
                    memory.RestoreJournal(transfer);
                memory.RestoreDetection(transfer, refresh);
                memory.RestoreInfidelity(data, transfer, refresh);
                memory.RestoreHarem(data, transfer, refresh);
                if (data != null)
                {
                    memory.RestoreExposure(pawn, data, refresh);
                    CheckPartTimers(pawn);
                }
                else
                    ClearExposure(pawn);
                if (!refresh)
                    memory.RestoreNews(transfer);
                if (data != null)
                {
                    memory.RestoreFixation(data, transfer);
                    memory.RestoreVisits(pawn, data);
                }
                SD("Detection.PawnFacts").GetMethod("Forget").Invoke(null, new object[] { pawn });
                if (!temporary && (transfer.Move || entry.duplicate || !memory.BelongsTo(pawn)))
                {
                    memory.Adopt(transfer);
                    entry.duplicate = false;
                }
            }
            catch (Exception ex)
            {
                entry.MarkRestoreFailed(pawn);
                Log.WarningOnce("[Altered Carbon] Could not restore Shame & Desire memories: " + ex, 5402163);
            }
        }
    }
}
