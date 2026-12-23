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
            Scribe_Deep.Look(ref progress, "progress");
            Scribe_Collections.Look(ref views, "views", LookMode.Deep);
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
        private static object Property(object obj, string name) =>
            AccessTools.Property(obj as Type ?? obj.GetType(), name).GetValue(obj is Type ? null : obj);
        private static IDictionary Journals => (IDictionary)Property(Narrative, "Journals");
        private static IDictionary Logs => (IDictionary)Property(Detection, "InteractionLogs");
        private static IDictionary Pairs => (IDictionary)Property(Detection, "InteractionProfiles");
        private static IDictionary Histories => (IDictionary)Property(Detection, "PawnHistories");
        private static object Data(Pawn pawn) => Component.GetMethod("Find").Invoke(null, new object[] { pawn });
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
                int index = 0;
                return value == null ? null : Copy(value, _ => resolve(people[index++]));
            }

            private static IExposable Copy(IExposable source, Func<Pawn, Pawn> map)
            {
                var copy = CopyListHelper.Clone(source);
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

        public static void Capture(ShameAndDesireCompatibilityEntry entry, Pawn pawn)
        {
            if (entry == null || entry.Pending || pawn == null || pawn.Dead || pawn.IsDummyPawn())
                return;
            try
            {
                bool empty = pawn.IsEmptySleeve();
                var data = empty ? Activator.CreateInstance(SD("SDPawnData")) : Data(pawn);
                if (data == null || !empty && !Allowed(pawn))
                    return;
                if (empty)
                    entry.ClearForEmptySleeve();

                var id = pawn.thingIDNumber;
                var log = empty ? null : Logs[id];
                var history = empty ? null : Histories[id];
                var snapshot = new ShameAndDesireMemory
                {
                    owner = id,
                    progress = Progress.Capture(data),
                    views = CaptureViews(data),
                    active = Record.Capture(Get<object>(data, "active")),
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
                    ladders = Records(data, "ladders"),
                    journal = Records(empty ? null : Journals[id], "entries"),
                    observed = Records(log, "ObserverInteractions"),
                    observers = Records(log, "ObservedInteractions"),
                    profiles = new()
                };
                if (empty)
                {
                    snapshot.news = new();
                    snapshot.cooldowns = new();
                    entry.memories = snapshot;
                    return;
                }
                if (pawn.HasRemoteStack(out var remote) && remote.Needlecasted && entry.memories is ShameAndDesireMemory previous)
                    snapshot.originalOwner = previous.originalOwner != 0 ? previous.originalOwner : previous.owner;
                if (history != null)
                    for (int i = 0; i < SeenFields.Length; i++)
                        if (Get<bool>(history, SeenFields[i]))
                            snapshot.seen |= 1 << i;

                foreach (long key in Pairs.Keys)
                    if ((int)(key >> 32) == id || (int)key == id)
                    {
                        var profile = Record.Capture(Pairs[key]);
                        if (profile != null)
                        {
                            profile.pairKey = key;
                            snapshot.profiles.Add(profile);
                        }
                    }
                snapshot.CaptureNews();
                entry.memories = snapshot;
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not store Shame & Desire memories: " + ex, 5402162);
            }
        }

        private sealed class Transfer
        {
            private readonly Dictionary<int, Pawn> pawns = new();
            public readonly Pawn pawn;
            public readonly int source, destination;
            public readonly bool copy, temporary, clearing;
            public Pawn Replacement => clearing ? null : pawn;
            public int Redirect(int id) => id == source ? (clearing ? -1 : destination) : id;
            public bool Move => !copy && !temporary && source != destination;

            public Transfer(int source, Pawn pawn, bool copy, bool clearing = false)
            {
                this.source = source;
                this.pawn = pawn;
                this.copy = copy;
                this.clearing = clearing;
                destination = pawn.thingIDNumber;
                temporary = AlteredCarbonManager.Instance.suppressBodyChangeRegistration;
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
            public bool Affected(int id) => id == destination || Move && id == source;
            public bool Old(Pawn other) => other?.thingIDNumber == source;
        }

        public static void Restore(ShameAndDesireCompatibilityEntry entry, Pawn pawn)
        {
            if (entry?.memories is not ShameAndDesireMemory memory || entry.Pending || pawn.Dead || pawn.IsDummyPawn() || pawn.IsEmptySleeve())
                return;
            try
            {
                if (Data(pawn) is not { } data || !Allowed(pawn))
                    return;

                var transfer = new Transfer(memory.originalOwner != 0 ? memory.originalOwner : memory.owner, pawn, entry.duplicate);
                if (transfer.Move)
                    RemapOthers(transfer);
                transfer.BindSnapshot(memory.owner);
                if (memory.progress != null || memory.owner != transfer.destination)
                    (memory.progress ?? new Progress()).Restore(data);
                memory.RestoreViews(data, transfer);
                memory.RestoreRelationships(data, transfer);
                memory.RestoreJournal(transfer);
                memory.RestoreDetection(transfer);
                memory.RestoreNews(transfer);
                memory.RestoreFixation(data, transfer);
                SD("Detection.PawnFacts").GetMethod("Forget").Invoke(null, new object[] { pawn });
                if (!transfer.temporary && entry.duplicate)
                {
                    entry.duplicate = false;
                    Capture(entry, pawn);
                }
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not restore Shame & Desire memories: " + ex, 5402163);
            }
        }

        private void RestoreFixation(object data, Transfer t)
        {
            Set(data, "fixationCooldownUntil", fixationCooldownUntil);
            Set(data, "nextFixationCheck", nextFixationCheck);
            Set(data, "nextActionTick", nextActionTick);
            Set(data, "lastActivityTick", lastActivityTick);
            Set(data, "lastEnded", lastEnded?.Restore(t.Resolve));
            var next = pending == null ? null : GenDefDatabase.GetDefSilentFail(SD("FixationDef"), pending, false);
            Set(data, "pending", ValidDefinition(data, next) ? next : null);
            var fixation = active?.Restore(t.Resolve);
            if (fixation != null)
            {
                var def = Get<Def>(fixation, "def");
                var target = Get<Pawn>(fixation, "target");
                if (!ValidDefinition(data, def) || Get<bool>(fixation, "ended") || Get<float>(fixation, "urge") >= 100f
                    || (active.HadTarget || Get<bool>(def, "targetsLover")) && (target == t.pawn || !Allowed(target))
                    || (bool)Property(fixation, "WithLover") && !LovePartnerRelationUtility.HasAnyLovePartner(t.pawn, false)
                    || (Get<bool>(def, "targetsLover") || (bool)Property(fixation, "WithLover") && target != null)
                        && !LovePartnerRelationUtility.LovePartnerRelationExists(t.pawn, target)
                    || fixation.GetType().Name == "Fixation_Step" && Property(fixation, "Step") == null
                    || (bool)AccessTools.Method(SD("FixationSystem"), "HeadGone").Invoke(null, new[] { fixation }))
                    fixation = null;
                else if (fixation.GetType().Name == "Fixation_Step")
                    RemapIds(Get<List<int>>(fixation, "countedWith"), t.Id, t.destination);
            }
            Set(data, "active", fixation);
            if (fixation == null)
                SD("FixationMoments").GetMethod("ClearStage").Invoke(null, new object[] { t.pawn });
        }

        private static bool ValidDefinition(object data, Def def)
        {
            if (def == null || Get<object>(def, "theme") is not { } theme || !(bool)Property(theme, "IsActive"))
                return false;
            if (!(bool)SD("FixationSystem").GetMethod("Prerequisites").Invoke(null, new[] { data, def }))
                return false;
            var kind = Get<object>(def, "kind");
            var settings = Property(SD("SDMod"), "Settings");
            if (!(bool)settings.GetType().GetMethod("KindEnabled").Invoke(settings, new[] { kind }))
                return false;
            var pawn = Get<Pawn>(data, "pawn");
            bool Has(object id) => id != null && (bool)SD("SDIdentity").GetMethod("Has").Invoke(null, new[] { pawn, id });
            if (Has(Get<object>(def, "notForIdentity")))
                return false;
            var identity = Get<object>(def, "identity");
            return kind.ToString() switch
            {
                "Expression" => Has(identity),
                "LettingGo" => Has(identity) && !(bool)SD("SDIdentity").GetMethod("IsPermanent").Invoke(null, new[] { pawn, identity }),
                "TurningPoint" or "Growth" => !Has(identity),
                _ => true
            };
        }
    }
}
