using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static readonly ConditionalWeakTable<Pawn, SleevePregnancy> pregnancies = new();

        private sealed class SleevePregnancy : IExposable
        {
            public int id, tick;
            public Pawn other;
            public bool noticed;

            public void ExposeData()
            {
                Scribe_Values.Look(ref id, "id");
                Scribe_Values.Look(ref tick, "tick");
                Scribe_References.Look(ref other, "other");
                Scribe_Values.Look(ref noticed, "noticed");
            }

            public static SleevePregnancy Read(object live)
            {
                if (live == null || Get<int>(live, "headPregnancy") == 0)
                    return null;
                return new SleevePregnancy
                {
                    id = Get<int>(live, "headPregnancy"),
                    other = Get<Pawn>(live, "headPregnancyOther"),
                    noticed = Get<bool>(live, "headPregnancyNoticed"),
                    tick = Get<int>(live, "headPregnancyTick")
                };
            }
        }

        internal static void ExposePregnancy(Pawn pawn)
        {
            if (HasHarem || HasInfidelity)
                ExposeParents(pawn);
            if (!HasHarem)
                return;
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (pregnancies.TryGetValue(pawn, out var saved))
                {
                    if (saved.other?.Discarded == true)
                        saved.other = null;
                    Scribe_Deep.Look(ref saved, "ac2SDHaremPregnancy");
                }
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                SleevePregnancy saved = null;
                Scribe_Deep.Look(ref saved, "ac2SDHaremPregnancy");
                pregnancies.Remove(pawn);
                if (saved != null)
                    pregnancies.Add(pawn, saved);
            }
        }

        private static void KeepPregnancy(Pawn pawn)
        {
            if (HaremType is not { } type)
                return;
            foreach (var profile in Profiles())
                if (Get<Pawn>(profile, "pawn") == pawn && SleevePregnancy.Read(ExistingTheme(profile, type)) is { } saved)
                {
                    pregnancies.Remove(pawn);
                    pregnancies.Add(pawn, saved);
                    return;
                }
        }

        private static void ReplaceHaremTheme(Pawn pawn, object profile, Type type, object incoming, Action initialize)
        {
            pregnancies.TryGetValue(pawn, out var cached);
            var saved = SleevePregnancy.Read(ExistingTheme(profile, type)) ?? cached;
            if (saved != null)
            {
                incoming ??= Activator.CreateInstance(type);
                Set(incoming, "headPregnancy", saved.id);
                Set(incoming, "headPregnancyOther", saved.other?.Discarded == true ? null : saved.other);
                Set(incoming, "headPregnancyNoticed", saved.noticed);
                Set(incoming, "headPregnancyTick", saved.tick);
            }
            ReplaceTheme(profile, type, incoming, initialize);
            if (cached != null && pregnancies.TryGetValue(pawn, out var current) && ReferenceEquals(cached, current))
                pregnancies.Remove(pawn);
        }

        private static IEnumerable<object> Chambers()
        {
            if (Get<object>(SD("HaremBedchambers"), "Instance") is { } world)
                foreach (object chamber in Get<IList>(world, "chambers"))
                    if (chamber != null)
                        yield return chamber;
        }

        private sealed class BedChoice : IExposable
        {
            private int bed, master, slept = -1;
            private bool chosen;

            public void ExposeData()
            {
                Scribe_Values.Look(ref bed, "bed");
                Scribe_Values.Look(ref master, "master");
                Scribe_Values.Look(ref slept, "slept", -1);
                Scribe_Values.Look(ref chosen, "chosen");
            }

            public BedChoice Copy() => (BedChoice)MemberwiseClone();

            public static List<BedChoice> Read(Pawn pawn)
            {
                var choices = new List<BedChoice>();
                foreach (object chamber in Chambers())
                {
                    if (Get<object>(chamber, "bed") is not { } bed || Get<Pawn>(chamber, "master") is not { } master)
                        continue;
                    bool chosen = Get<List<Pawn>>(chamber, "setByPlayer").Contains(pawn);
                    bool slept = Get<Dictionary<Pawn, int>>(chamber, "slept").TryGetValue(pawn, out int tick);
                    if (chosen || slept)
                        choices.Add(new BedChoice { bed = Get<int>(bed, "thingIDNumber"), master = master.thingIDNumber,
                            chosen = chosen, slept = slept ? tick : -1 });
                }
                return choices;
            }

            public static void Forget(int id)
            {
                foreach (object chamber in Chambers())
                {
                    var choices = Get<List<Pawn>>(chamber, "setByPlayer");
                    if (Get<Pawn>(chamber, "master")?.thingIDNumber == id)
                        choices.Clear();
                    else
                        choices.RemoveAll(p => p?.thingIDNumber == id);
                    var slept = Get<Dictionary<Pawn, int>>(chamber, "slept");
                    foreach (var pawn in slept.Keys.Where(p => p.thingIDNumber == id).ToList())
                        slept.Remove(pawn);
                }
            }

            public void Restore(Transfer t)
            {
                var rules = SD("HaremBedchamber");
                foreach (object chamber in Chambers())
                {
                    var owner = Get<Pawn>(chamber, "master");
                    if (owner?.thingIDNumber != master || owner == t.pawn || !Participant(owner)
                        || Get<object>(chamber, "bed") is not { } current || Get<int>(current, "thingIDNumber") != bed
                        || rules.GetMethod("OffReason").Invoke(null, new[] { chamber }) != null)
                        continue;
                    if (slept >= 0)
                        Get<Dictionary<Pawn, int>>(chamber, "slept")[t.pawn] = slept;
                    if (!chosen || !((IEnumerable<Pawn>)rules.GetMethod("Candidates").Invoke(null, new object[] { owner })).Contains(t.pawn)
                        || (bool)AccessTools.Method(rules, "Forbidden").Invoke(null, new[] { chamber, t.pawn }))
                        continue;
                    var choices = Get<List<Pawn>>(chamber, "setByPlayer");
                    if (!choices.Contains(t.pawn))
                        choices.Add(t.pawn);
                }
            }
        }

        internal static void CancelCourtEvents(Pawn pawn)
        {
            if (!HasHarem || pawn == null || pawn.IsDummyPawn())
                return;
            try
            {
                EndCourtEvents(pawn);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not close a Shame & Desire court event: " + ex, 5402174);
            }
        }

        private static void EndCourtEvents(Pawn pawn)
        {
            var rules = SD("HaremBedchamber");
            if (Heads is { } heads && (Get<Pawn>(heads, "head") == pawn || Get<Pawn>(heads, "companion") == pawn))
                rules.GetMethod("EndNight", new[] { heads.GetType() }).Invoke(null, new[] { heads });
            foreach (object chamber in Chambers().ToList())
            {
                var companions = Get<List<Pawn>>(chamber, "companions");
                if (Get<Pawn>(chamber, "master") != pawn && !companions.Contains(pawn))
                    continue;
                var displaced = companions.ToList();
                rules.GetMethod("EndNight", new[] { chamber.GetType() }).Invoke(null, new[] { chamber });
                var homes = Get<IDictionary>(chamber, "homeBeds");
                foreach (var sleeper in displaced)
                    if (sleeper != null)
                        homes.Remove(sleeper);
            }
            CancelCourtLetters(pawn.thingIDNumber);
            if (SD("HaremSacredAct").GetMethod("RitualOf").Invoke(null, new object[] { pawn }) is { } ritual
                && (Role(ritual, "head") == pawn || Role(ritual, "chosen") == pawn))
                AccessTools.Method(ritual.GetType(), "Cancel").Invoke(ritual, null);
        }

        private static Pawn Role(object ritual, string role) =>
            (Pawn)AccessTools.Method(ritual.GetType(), "PawnWithRole").Invoke(ritual, new object[] { role });

        internal static bool ValidCourtRitual(object ritual)
        {
            var head = Role(ritual, "head");
            var chosen = Role(ritual, "chosen");
            return head != null && head == RecognizedHead() && head != chosen && Participant(chosen)
                && !(chosen.HasRemoteStack(out var remote) && remote.Needlecasted)
                && SD("HaremSacredAct").GetMethod("ChosenBlockedReason").Invoke(null, new[] { chosen, Property(ritual, "Ritual") }) == null;
        }

        private static void CancelCourtLetters(int id)
        {
            if (Property(typeof(Find), "LetterStack") is not { } stack)
                return;
            var letters = (IEnumerable)Property(stack, "LettersListForReading");
            foreach (object letter in letters.Cast<object>().Where(SD("ChoiceLetter_PrimaeNoctis").IsInstanceOfType).ToList())
            {
                var head = Get<Pawn>(letter, "head");
                var claimed = Get<Pawn>(letter, "claimed");
                var spouse = Get<Pawn>(letter, "spouse");
                if (head?.thingIDNumber != id && claimed?.thingIDNumber != id && spouse?.thingIDNumber != id)
                    continue;
                AccessTools.Method(stack.GetType(), "RemoveLetter").Invoke(stack, new[] { letter });
                EndCourtWedding(claimed, spouse);
            }
        }

        internal static bool ValidCourtWedding(Pawn first, Pawn second)
        {
            var night = SD("Weddings").GetMethod("NightOf").Invoke(null, new object[] { first, second });
            if (night == null || Get<string>(night, "variant") != "PrimaeNoctis"
                || !(bool)SD("HaremRules").GetMethod("IsSpouse").Invoke(null, new object[] { first, second }))
                return false;
            var asWedding = night.GetType().GetMethod("AsWedding", new[] { typeof(bool) });
            var wedding = asWedding != null
                ? asWedding.Invoke(night, new object[] { Get<bool>(night, "called") })
                : night.GetType().GetMethod("AsWedding", Type.EmptyTypes)?.Invoke(night, null);
            if (wedding == null)
                return false;
            var rules = SD("HaremWedding");
            return (bool)rules.GetMethod("CanClaim").Invoke(null, new[] { wedding })
                && (Pawn)rules.GetMethod("Claimed").Invoke(null, new[] { RecognizedHead(), wedding }) == first;
        }

        internal static void EndCourtWedding(Pawn first, Pawn second)
        {
            if (first == null || second == null)
                return;
            var weddings = SD("Weddings");
            var night = weddings.GetMethod("NightOf").Invoke(null, new object[] { first, second });
            if (night != null && Get<string>(night, "variant") == "PrimaeNoctis")
                weddings.GetMethod("End").Invoke(null, new[] { night });
        }

        private static void RemapCourtMarks(HashSet<string> marks, Transfer t)
        {
            if (!HasHarem || marks.Count == 0)
                return;
            foreach (var key in marks.Where(s => s != null && s.Contains(":harem:")).ToList())
            {
                int start = key.IndexOf(":harem:", StringComparison.Ordinal);
                int pair = key.IndexOf(':', start + 7);
                if (start <= 0 || pair < 0 || key.Substring(start + 7, pair - start - 7) is not
                    ("known" or "forced" or "softened" or "turneddown" or "seen"))
                    continue;
                int visit = key.IndexOf('#', pair + 1);
                int end = visit < 0 ? key.Length : visit;
                var ids = key.Substring(pair + 1, end - pair - 1).Split('+');
                if (ids.Length != 2 || !int.TryParse(ids[0], out int a) || !int.TryParse(ids[1], out int b)
                    || a != t.source && b != t.source)
                    continue;
                marks.Remove(key);
                if (t.clearing)
                    continue;
                a = t.Redirect(a);
                b = t.Redirect(b);
                if (a != b)
                    marks.Add(key.Substring(0, pair + 1) + Math.Min(a, b) + "+" + Math.Max(a, b) + key.Substring(end));
            }
        }

        private static bool ValidDuty(object fixation, Pawn head, Pawn target)
        {
            int deadline = Get<int>(fixation, "deadlineTick");
            if (head != RecognizedHead() || deadline > 0 && deadline <= Now)
                return false;
            if (fixation.GetType().Name != "Fixation_HeadWin")
                return true;
            if (target == null || Get<int>(fixation, "goalTier") < 0
                || !(bool)Gate.GetMethod("IsColonyMember").Invoke(null, new object[] { target })
                || (bool)SD("HaremRules").GetMethod("IsMember").Invoke(null, new object[] { head, target }))
                return false;
            var live = ExistingTheme(Data(head), HaremType);
            return live == null || !Get<IList>(live, "suits").Cast<object>().Any(row =>
                row != null && Get<Pawn>(row, "pawn") == target && Get<bool>(row, "givenUp"));
        }

        private sealed class DutyGoal : ThemeGoal
        {
            public bool win;
            private int goalTier, stepsMade, lastCountTick;
            private float satisfaction;
            protected override string Definition => win ? "SD_Duty_Win" : "SD_Fix_VisitMember";
            protected override Type GoalType => HaremOn ? SD(win ? "Fixation_HeadWin" : "Fixation_HeadDuty") : null;

            public override void ExposeData()
            {
                base.ExposeData();
                if (Scribe.mode != LoadSaveMode.LoadingVars || !win)
                    Scribe_Values.Look(ref win, "win");
                Scribe_Values.Look(ref satisfaction, "satisfaction");
                Scribe_Values.Look(ref lastCountTick, "lastCountTick", -99999999);
                Scribe_Values.Look(ref goalTier, "goalTier", -1);
                Scribe_Values.Look(ref stepsMade, "stepsMade");
            }

            protected override void Read(object source)
            {
                satisfaction = Get<float>(source, "satisfaction");
                lastCountTick = Get<int>(source, "lastCountTick");
                if (win)
                {
                    goalTier = Get<int>(source, "goalTier");
                    stepsMade = Get<int>(source, "stepsMade");
                }
            }

            protected override void Apply(object goal)
            {
                Set(goal, "satisfaction", satisfaction);
                Set(goal, "lastCountTick", lastCountTick);
                if (win)
                {
                    Set(goal, "goalTier", goalTier);
                    Set(goal, "stepsMade", stepsMade);
                }
            }
        }
    }
}
