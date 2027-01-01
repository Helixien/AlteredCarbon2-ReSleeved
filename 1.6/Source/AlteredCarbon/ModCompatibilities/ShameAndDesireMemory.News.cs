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
        private static IList Known => Get<IList>(Knows, "knows");
        private static IList Held => Get<IList>(Knows, "held");
        private static Dictionary<(int witness, int participant, int encounter), int> Secrets =>
            Get<Dictionary<(int, int, int), int>>(SD("SDSecrets"), "kept");
        private static Dictionary<string, int> Cooldowns =>
            Get<object>(SD("SDCooldowns"), "instance") is { } instance ? Get<Dictionary<string, int>>(instance, "expiries") : null;

        private static IDictionary SpeechCooldowns => Get<IDictionary>(SD("NarrativeSpeech"), "cooldowns");

        private enum NewsKind { Witness, Secret, Held, Speech }

        private sealed class News : IExposable
        {
            public NewsKind kind;
            public int witness, participant, encounter, tick, partner = -1;
            public string speechType;
            public HistoryEventDef history;
            public Precept precept;
            public int compIndex = -1;

            public void ExposeData()
            {
                Scribe_Values.Look(ref kind, "kind");
                Scribe_Values.Look(ref witness, "witness");
                Scribe_Values.Look(ref participant, "participant");
                Scribe_Values.Look(ref encounter, "encounter");
                Scribe_Values.Look(ref tick, "tick");
                if (kind == NewsKind.Speech)
                    Scribe_Values.Look(ref speechType, "speechType");
                if (kind == NewsKind.Held)
                {
                    Scribe_Values.Look(ref partner, "partner", -1);
                    Scribe_Defs.Look(ref history, "history");
                    Scribe_References.Look(ref precept, "precept");
                    Scribe_Values.Look(ref compIndex, "compIndex", -1);
                }
            }

            public bool Current => kind == NewsKind.Speech ? tick > Now : Now - tick <= 5 * GenDate.TicksPerDay
                && (kind != NewsKind.Held || precept?.ideo != null && precept.ideo.PreceptsListForReading.Contains(precept)
                    && Find.IdeoManager.IdeosListForReading.Contains(precept.ideo));

            public void Apply(Transfer t, int owner)
            {
                if (!Current || t.copy && witness != owner)
                    return;
                int who = t.Id(witness), about = t.Id(participant);
                if (who == about || !PartnerAllowed(t.Resolve(witness)) || !PartnerAllowed(t.Resolve(participant)))
                    return;
                if (kind == NewsKind.Speech)
                {
                    var current = SpeechCooldowns;
                    var keyType = current.GetType().GetGenericArguments()[0];
                    var interaction = keyType.GetGenericArguments()[2];
                    if (speechType != null && Enum.IsDefined(interaction, speechType))
                        current[Activator.CreateInstance(keyType, who, about, Enum.Parse(interaction, speechType))] = tick;
                    return;
                }
                if (kind == NewsKind.Secret)
                {
                    Secrets[(who, about, encounter)] = tick;
                    return;
                }
                if (kind == NewsKind.Witness)
                {
                    var records = Known;
                    var record = Activator.CreateInstance(records.GetType().GetGenericArguments()[0], true);
                    Set(record, "knower", who);
                    Set(record, "doer", about);
                    Set(record, "encounter", encounter);
                    Set(record, "tick", tick);
                    records.Add(record);
                    return;
                }
                var member = t.Resolve(witness);
                var doer = t.Resolve(participant);
                var other = t.Resolve(partner);
                if (history == null || !Allowed(member) || !Allowed(doer) || partner >= 0 && !Allowed(other)
                    || compIndex < 0 || precept.def?.comps == null || compIndex >= precept.def.comps.Count
                    || precept.def.comps[compIndex] is not PreceptComp_KnowsMemoryThought comp)
                    return;

                var held = Held;
                var item = Activator.CreateInstance(held.GetType().GetGenericArguments()[0], true);
                Set(item, "member", member);
                Set(item, "doer", doer);
                Set(item, "partner", other);
                Set(item, "precept", precept);
                Set(item, "comp", comp);
                Set(item, "encounter", encounter);
                Set(item, "tick", tick);
                Set(item, "ev", other == null ? new HistoryEvent(history, doer.Named(HistoryEventArgsNames.Doer))
                    : new HistoryEvent(history, doer.Named(HistoryEventArgsNames.Doer), other.Named("PARTNER")));
                held.Add(item);
            }
        }

        private static int Person(object item, string field) => Get<Pawn>(item, field)?.thingIDNumber ?? -1;

        private static int KeyPeople(string key)
        {
            if (key.StartsWith("SD.Core.Joined.") || key.StartsWith("SD.Core.GuestRape."))
                return 1;
            if (SymmetricPair(key) || key.StartsWith("SD.Core.ElToroCaught.") || key.StartsWith("SD.Core.Place."))
                return 2;
            return 0;
        }

        private static bool SymmetricPair(string key) => key.StartsWith("SD.Core.Wedding.") || key.StartsWith("SD.Core.Kissed.");

        private static bool Includes(string key, int id)
        {
            int count = KeyPeople(key);
            if (count == 0)
                return key.IndexOf(id.ToString(), StringComparison.Ordinal) >= 0 && ThemeTimer.Parse(key)?.Includes(id) == true;
            var parts = key.Split('.');
            return parts[parts.Length - 1] == id.ToString() || count == 2 && parts[parts.Length - 2] == id.ToString();
        }

        private void CaptureNews()
        {
            news = new();
            foreach (var item in Known)
            {
                int who = Get<int>(item, "knower"), about = Get<int>(item, "doer");
                if (who == owner || about == owner)
                    news.Add(new News { witness = who, participant = about, encounter = Get<int>(item, "encounter"), tick = Get<int>(item, "tick") });
            }
            foreach (var pair in Secrets)
            {
                var (who, about, encounter) = pair.Key;
                if (who == owner || about == owner)
                    news.Add(new News { kind = NewsKind.Secret, witness = who, participant = about, encounter = encounter, tick = pair.Value });
            }
            foreach (var item in Held)
            {
                int who = Person(item, "member"), about = Person(item, "doer"), other = Person(item, "partner");
                if (who != owner && about != owner && other != owner)
                    continue;
                var precept = Get<Precept>(item, "precept");
                news.Add(new News
                {
                    kind = NewsKind.Held, witness = who, participant = about, partner = other, precept = precept,
                    encounter = Get<int>(item, "encounter"), tick = Get<int>(item, "tick"),
                    history = Get<HistoryEvent>(item, "ev").def,
                    compIndex = precept?.def?.comps?.IndexOf(Get<PreceptComp_KnowsMemoryThought>(item, "comp")) ?? -1
                });
            }
            foreach (DictionaryEntry pair in SpeechCooldowns)
            {
                int who = Get<int>(pair.Key, "Item1"), about = Get<int>(pair.Key, "Item2");
                if ((who == owner || about == owner) && (int)pair.Value > Now)
                    news.Add(new News
                    {
                        kind = NewsKind.Speech, witness = who, participant = about,
                        speechType = Get<object>(pair.Key, "Item3").ToString(), tick = (int)pair.Value
                    });
            }
            cooldowns = Cooldowns?.Where(pair => pair.Value > Now && Includes(pair.Key, owner)).ToDictionary(x => x.Key, x => x.Value);
        }

        private static void ClearNews(Transfer t)
        {
            var known = Known;
            for (int i = known.Count - 1; i >= 0; i--)
            {
                if (t.Affected(Get<int>(known[i], "knower")) || t.Affected(Get<int>(known[i], "doer")))
                    known.RemoveAt(i);
            }
            var secrets = Secrets;
            foreach (var key in secrets.Keys.Where(k => t.Affected(k.witness) || t.Affected(k.participant)).ToList())
                secrets.Remove(key);
            var held = Held;
            for (int i = held.Count - 1; i >= 0; i--)
            {
                if (t.Affected(Person(held[i], "member")) || t.Affected(Person(held[i], "doer")) || t.Affected(Person(held[i], "partner")))
                    held.RemoveAt(i);
            }
            var speech = SpeechCooldowns;
            foreach (var key in speech.Keys.Cast<object>().Where(k => t.Affected(Get<int>(k, "Item1")) || t.Affected(Get<int>(k, "Item2"))).ToList())
                speech.Remove(key);
            if (Cooldowns is { } current)
                foreach (string key in current.Keys.Where(key => Includes(key, t.destination) || t.Move && Includes(key, t.source)).ToList())
                    current.Remove(key);
        }

        private void RestoreNews(Transfer t)
        {
            bool casterReturning = t.temporary && ShameAndDesire_Patch.Returning?.Source is Hediff_NeuralStack source
                && source.pawn == t.pawn;
            var records = new List<News>();
            var timers = new Dictionary<string, int>();
            if (!t.copy && (t.Move || t.source == t.destination && (!t.temporary || casterReturning)))
                IncludeLive(t.source);

            foreach (var item in news)
                if (item != null && (!t.copy || item.witness == owner))
                    records.Add(item);
            IncludeTimers(cooldowns);

            var latest = records.Where(item => item.Current)
                .GroupBy(item => (item.kind, t.Id(item.witness), t.Id(item.participant), item.encounter,
                    t.Id(item.partner), item.speechType, (item.history, item.precept, item.compIndex,
                        item.kind == NewsKind.Held && item.encounter == 0 ? item.tick : 0)))
                .Select(group => group.OrderByDescending(item => item.tick).First()).ToList();
            var witnessed = latest.Where(item => item.kind == NewsKind.Witness)
                .ToDictionary(item => (t.Id(item.witness), t.Id(item.participant), item.encounter), item => item.tick);

            ClearNews(t);
            foreach (var item in latest)
            {
                if (item.kind == NewsKind.Held && (witnessed.TryGetValue((t.Id(item.witness), t.Id(item.participant), item.encounter),
                        out int learned) && learned >= item.tick || Told(t.Resolve(item.witness), item.encounter)))
                    continue;
                item.Apply(t, owner);
            }
            if (Cooldowns is { } current)
                foreach (var pair in timers)
                    if (!current.TryGetValue(pair.Key, out int expiry) || pair.Value > expiry)
                        current[pair.Key] = pair.Value;

            void IncludeLive(int id)
            {
                var live = new ShameAndDesireMemory { owner = id };
                live.CaptureNews();
                records.AddRange(live.news);
                IncludeTimers(live.cooldowns);
            }

            void IncludeTimers(Dictionary<string, int> values)
            {
                if (values == null)
                    return;
                foreach (var pair in values)
                    if (pair.Value > Now && RemapCooldown(pair.Key, t.Id, t) is string key
                        && (!timers.TryGetValue(key, out int expiry) || pair.Value > expiry))
                        timers[key] = pair.Value;
            }
        }

        private static bool Told(Pawn pawn, int encounter)
        {
            if (pawn == null || encounter == 0)
                return false;
            var story = SD("EncounterStory");
            var entry = story.GetMethod("EntryOf").Invoke(null, new object[] { pawn, encounter });
            return entry != null && IsTold(entry);
        }

        private static readonly System.Reflection.MethodInfo StoryTold = SD("EncounterStory")?.GetMethod("IsTold");
        private static bool IsTold(object story) => StoryTold?.Invoke(null, new[] { story }) is true;

        private static string RemapCooldown(string key, Func<int, int> map, Transfer transfer = null)
        {
            if (transfer?.copy == true && SymmetricPair(key))
                return null;
            int count = KeyPeople(key);
            if (count == 0)
                return ThemeTimer.Parse(key)?.Remap(map, transfer);
            var parts = key.Split('.');
            int last = parts.Length - 1;
            for (int i = parts.Length - count; i <= last; i++)
                if (int.TryParse(parts[i], out var id))
                    parts[i] = map(id).ToString();
            if (count == 2 && parts[last - 1] == parts[last])
                return null;
            if (SymmetricPair(key))
            {
                if (parts.Length != 5 || !int.TryParse(parts[last - 1], out int a) || !int.TryParse(parts[last], out int b)
                    || a <= 0 || b <= 0)
                    return null;
                if (a > b)
                    (parts[last - 1], parts[last]) = (parts[last], parts[last - 1]);
            }
            return string.Join(".", parts);
        }
    }
}
