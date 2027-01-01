using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private sealed class PreferenceGoal : ThemeGoal
        {
            private int lastCountTick;
            private float satisfaction;
            protected override string Definition => "SD_Fix_CumCraving";
            protected override Type GoalType => Preferences.Type == null ? null : SD("Preferences.Fixation_CumCraving");

            public override void ExposeData()
            {
                base.ExposeData();
                Scribe_Values.Look(ref lastCountTick, "lastCountTick", -99999999);
                Scribe_Values.Look(ref satisfaction, "satisfaction");
            }

            protected override void Read(object source)
            {
                lastCountTick = Get<int>(source, "lastCountTick");
                satisfaction = Get<float>(source, "satisfaction");
            }

            protected override void Apply(object goal)
            {
                Set(goal, "lastCountTick", lastCountTick);
                Set(goal, "satisfaction", satisfaction);
            }
        }

        private sealed class Taste : IExposable
        {
            public string name, favorite;
            public float value, ideal, tolerance;
            public int wish;
            public bool wished;

            public void ExposeData()
            {
                Scribe_Values.Look(ref name, "def");
                Scribe_Values.Look(ref favorite, "favorite");
                Scribe_Values.Look(ref value, "value");
                Scribe_Values.Look(ref ideal, "ideal", 0.5f);
                Scribe_Values.Look(ref tolerance, "tolerance", 0.35f);
                Scribe_Values.Look(ref wish, "wish");
                Scribe_Values.Look(ref wished, "wished");
            }

            public static Taste Capture(object state, Def def) => new()
            {
                name = def.defName,
                favorite = (PreferenceTypes.Favorite?.GetValue(state) as Def)?.defName,
                value = Get<float>(state, "value"),
                ideal = Get<float>(state, "ideal"),
                tolerance = Get<float>(state, "tolerance"),
                wish = Get<int>(state, "wish"),
                wished = Get<bool>(state, "wished")
            };

            public object Restore(Def def)
            {
                var state = Activator.CreateInstance(PreferenceTypes.State);
                Set(state, "def", def);
                Set(state, "value", value);
                Set(state, "ideal", ideal);
                Set(state, "tolerance", tolerance);
                Set(state, "wish", wish);
                Set(state, "wished", wished);
                if (!string.IsNullOrEmpty(favorite) && PreferenceTypes.Favorite is { } field)
                    field.SetValue(state, GenDefDatabase.GetDefSilentFail(field.FieldType, favorite, false));
                return state;
            }
        }

        private static class PreferenceTypes
        {
            internal static readonly Type Data = SD("Preferences.PreferencesData");
            internal static readonly Type State = SD("Preferences.TasteState");
            internal static readonly System.Reflection.FieldInfo Favorite = State?.GetField("favorite");
            internal static readonly Type Definition = SD("Preferences.TasteDef");
        }

        private sealed class Preferences : IExposable
        {
            private static readonly string[] packages = { "eagleowl.sd.preferences" };
            internal static Type Type => ModLister.AnyModActiveNoSuffix(packages) ? PreferenceTypes.Data : null;

            private List<Taste> tastes = new();
            private bool seeded, wishesKnown;
            private string curious, baselineBody;
            private int curiousUntil, lastQuirkChange, bodyConfidenceTick, seenDay;
            private float bodyConfidence, cumSwallowed;
            private Dictionary<string, int> highSince, quirkFed, sizeNights, seenToday;
            public Dictionary<string, int> sizeNightWith;
            public bool pending;

            public void ExposeData()
            {
                Scribe_Collections.Look(ref tastes, "tastes", LookMode.Deep);
                Scribe_Values.Look(ref seeded, "seeded");
                Scribe_Values.Look(ref wishesKnown, "wishesKnown");
                Scribe_Values.Look(ref curious, "curious");
                Scribe_Values.Look(ref curiousUntil, "curiousUntil");
                Scribe_Values.Look(ref lastQuirkChange, "lastQuirkChange", -1);
                Scribe_Values.Look(ref bodyConfidence, "bodyConfidence");
                Scribe_Values.Look(ref bodyConfidenceTick, "bodyConfidenceTick");
                Scribe_Values.Look(ref seenDay, "seenDay", -1);
                Scribe_Values.Look(ref baselineBody, "baselineBody");
                Scribe_Values.Look(ref cumSwallowed, "cumSwallowed", -1f);
                Scribe_Collections.Look(ref highSince, "highSince", LookMode.Value, LookMode.Value);
                Scribe_Collections.Look(ref quirkFed, "quirkFed", LookMode.Value, LookMode.Value);
                Scribe_Collections.Look(ref sizeNights, "sizeNights", LookMode.Value, LookMode.Value);
                Scribe_Collections.Look(ref sizeNightWith, "sizeNightWith", LookMode.Value, LookMode.Value);
                Scribe_Collections.Look(ref seenToday, "seenToday", LookMode.Value, LookMode.Value);
                Scribe_Values.Look(ref pending, "pending");
                if (Scribe.mode == LoadSaveMode.LoadingVars && Type == null)
                    pending = true;
            }

            private static Dictionary<string, int> CopyOf(Dictionary<string, int> source) =>
                source == null ? new() : new(source);

            public Preferences Copy()
            {
                var copy = (Preferences)MemberwiseClone();
                copy.tastes = tastes?.ConvertAll(item => item == null ? null : CopyListHelper.Clone(item));
                copy.highSince = CopyOf(highSince);
                copy.quirkFed = CopyOf(quirkFed);
                copy.sizeNights = CopyOf(sizeNights);
                copy.sizeNightWith = CopyOf(sizeNightWith);
                copy.seenToday = CopyOf(seenToday);
                return copy;
            }

            private static Dictionary<string, int> Names(object data, string key)
            {
                var values = new Dictionary<string, int>();
                if (Get<IDictionary>(data, key) is { } source)
                    foreach (DictionaryEntry item in source)
                        if (item.Key is Def def && def.defName != null)
                            values[def.defName] = (int)item.Value;
                return values;
            }

            public static Preferences Capture(object data, string body)
            {
                var saved = new Preferences
                {
                    seeded = Get<bool>(data, "seeded"),
                    wishesKnown = Get<bool>(data, "wishesKnown"),
                    curious = Get<Def>(data, "curious")?.defName,
                    curiousUntil = Get<int>(data, "curiousUntil"),
                    lastQuirkChange = Get<int>(data, "lastQuirkChange"),
                    bodyConfidence = Get<float>(data, "bodyConfidence"),
                    bodyConfidenceTick = Get<int>(data, "bodyConfidenceTick"),
                    seenDay = Get<int>(data, "seenDay"),
                    baselineBody = body,
                    cumSwallowed = Get<float>(data, "cumSwallowed"),
                    highSince = Names(data, "highSince"),
                    seenToday = Names(data, "seenToday"),
                    quirkFed = CopyOf(Get<Dictionary<string, int>>(data, "quirkFed")),
                    sizeNights = CopyOf(Get<Dictionary<string, int>>(data, "sizeNights")),
                    sizeNightWith = Recent(Get<Dictionary<string, int>>(data, "sizeNightWith"), body)
                };
                if (Get<IList>(data, "tastes") is { } states)
                    foreach (var state in states)
                        if (state != null && Get<Def>(state, "def") is { defName: not null } def)
                            saved.tastes.Add(Taste.Capture(state, def));
                return saved;
            }

            private static Def FindTaste(string name) => string.IsNullOrEmpty(name) ? null :
                GenDefDatabase.GetDefSilentFail(PreferenceTypes.Definition, name, false);

            private static void Resolve(object data, string key, Dictionary<string, int> values)
            {
                if (values == null)
                    return;
                var target = Get<IDictionary>(data, key);
                foreach (var item in values)
                    if (FindTaste(item.Key) is { } def)
                        target[def] = item.Value;
            }

            private static Dictionary<string, int> Recent(Dictionary<string, int> values, string self)
            {
                var recent = new Dictionary<string, int>();
                if (values != null)
                    foreach (var item in values)
                        if (item.Key != self && CurrentNight(item.Value))
                            recent[item.Key] = item.Value;
                return recent;
            }

            public object Restore(Pawn pawn)
            {
                string body = pawn.GetUniqueLoadID();
                var data = Activator.CreateInstance(Type);
                var states = Get<IList>(data, "tastes");
                var added = new HashSet<Def>();
                if (tastes != null)
                    foreach (var item in tastes)
                        if (FindTaste(item?.name) is { } def && added.Add(def))
                            states.Add(item.Restore(def));
                Set(data, "seeded", seeded);
                Set(data, "wishesKnown", wishesKnown);
                var current = curiousUntil > Now ? FindTaste(curious) : null;
                Set(data, "curious", current);
                Set(data, "curiousUntil", current == null ? 0 : curiousUntil);
                Set(data, "lastQuirkChange", lastQuirkChange);
                Set(data, "bodyConfidence", bodyConfidence);
                Set(data, "bodyConfidenceTick", bodyConfidenceTick);
                Set(data, "seenDay", seenDay);
                float baseline = cumSwallowed;
                if (baselineBody != body || pending)
                {
                    var consumed = DefDatabase<RecordDef>.GetNamedSilentFail("Cumpilation_NumOfConsumedCum");
                    baseline = consumed == null || pawn.records == null ? -1f : pawn.records.GetValue(consumed);
                }
                Set(data, "cumSwallowed", baseline);
                Resolve(data, "highSince", highSince);
                Resolve(data, "seenToday", seenToday);
                Set(data, "quirkFed", CopyOf(quirkFed));
                Set(data, "sizeNights", CopyOf(sizeNights));
                Set(data, "sizeNightWith", Recent(sizeNightWith, body));
                return data;
            }
        }

        private void RestorePreferences(object data, Pawn pawn)
        {
            var type = Preferences.Type;
            if (type == null)
            {
                if (preferences != null)
                    preferences.pending = true;
                return;
            }
            if (preferences == null && ExistingTheme(data, type) == null)
                return;
            var incoming = preferences?.Restore(pawn);
            bool pending = preferences?.pending == true;
            if (pending)
                preferences.pending = false;
            try
            {
                ReplaceTheme(data, type, incoming, () =>
                {
                    ForgetPreferences(pawn);
                    if (incoming != null && Get<bool>(incoming, "seeded")
                        && Get<object>(SD("Preferences.PreferencesDefOf"), "SD_Preferences") is { } theme
                        && (bool)Property(theme, "IsActive"))
                        SD("Preferences.OwnBody").GetMethod("Look").Invoke(null, new object[] { pawn });
                });
            }
            catch
            {
                if (pending)
                    preferences.pending = true;
                throw;
            }
        }

        private static void ForgetPreferences(Pawn pawn)
        {
            if (Preferences.Type == null)
                return;
            SD("Preferences.BodyImage").GetMethod("Forget").Invoke(null, new object[] { pawn });
            SD("Preferences.TasteAttraction").GetMethod("Reset").Invoke(null, null);
            AccessTools.TypeByName("CalculationHelpers.OpinionWhy").GetMethod("Reset").Invoke(null, null);
            SD("Preferences.OpinionHelper").GetMethod("ClearRuntimeMemories").Invoke(null, null);
        }

        private static Dictionary<string, int> Nights(object data)
        {
            if (data is ShameAndDesireMemory memory)
                return memory.preferences?.sizeNightWith;
            return ExistingTheme(data, Preferences.Type) is { } live ? Get<Dictionary<string, int>>(live, "sizeNightWith") : null;
        }

        private static bool CurrentNight(int tick) => tick >= 0 && tick <= Now && Now - tick < GenDate.TicksPerDay;

        private static void RememberNight(Dictionary<string, int> nights, string key, int tick)
        {
            if (nights != null && key != null && CurrentNight(tick)
                && (!nights.TryGetValue(key, out int last) || last < tick))
                nights[key] = tick;
        }

        private static void RemapNights(object data, Transfer t)
        {
            if (Nights(data) is not { Count: > 0 } nights)
                return;
            string source = t.clearing ? t.pawn.GetUniqueLoadID() : t.host?.GetUniqueLoadID() ?? t.sourceKey;
            string target = t.clearing ? null : t.pawn?.GetUniqueLoadID() ?? StackKey(t.destination);
            Move(source);
            Move(StackKey(t.source));

            void Move(string old)
            {
                if (old == null || old == target || !nights.TryGetValue(old, out int tick))
                    return;
                nights.Remove(old);
                RememberNight(nights, target, tick);
            }
        }
    }
}
