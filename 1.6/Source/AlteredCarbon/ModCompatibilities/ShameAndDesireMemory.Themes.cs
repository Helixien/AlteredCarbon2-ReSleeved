using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private abstract class ThemeGoal : IExposable
        {
            private int startTick, deadlineTick, durationTicks, toldStage;
            private float urge, finishQuality;

            protected abstract string Definition { get; }
            protected abstract Type GoalType { get; }
            protected abstract void Read(object source);
            protected abstract void Apply(object goal);

            public virtual void ExposeData()
            {
                Scribe_Values.Look(ref startTick, "startTick");
                Scribe_Values.Look(ref deadlineTick, "deadlineTick");
                Scribe_Values.Look(ref durationTicks, "durationTicks");
                Scribe_Values.Look(ref toldStage, "toldStage", -1);
                Scribe_Values.Look(ref urge, "urge");
                Scribe_Values.Look(ref finishQuality, "finishQuality", 1f);
            }

            private static ThemeGoal For(string name) => name switch
            {
                "SD_Fix_CumCraving" => new PreferenceGoal(),
                "SD_Fix_SeeLover" => new WatchGoal { lover = true },
                "SD_Fix_SeeAnyone" => new WatchGoal(),
                "SD_Fix_VisitMember" => new DutyGoal(),
                "SD_Duty_Win" => new DutyGoal { win = true },
                _ => null
            };

            public static Record ReadLegacy()
            {
                if (Scribe.mode != LoadSaveMode.LoadingVars || !Scribe.EnterNode("active"))
                    return null;
                try
                {
                    if (!Scribe.EnterNode("value"))
                        return null;
                    ThemeGoal goal;
                    try
                    {
                        string name = null;
                        Scribe_Values.Look(ref name, "def");
                        goal = For(name);
                        if (goal == null)
                            return null;
                        goal.ExposeData();
                    }
                    finally
                    {
                        Scribe.ExitNode();
                    }
                    List<int> people = null;
                    Scribe_Collections.Look(ref people, "people", LookMode.Value);
                    var record = new Record { value = goal };
                    if (people != null)
                        record.People.AddRange(people);
                    return record;
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }

            public static Record Capture(object source)
            {
                if (source?.GetType().FullName is not ("ShameAndDesire.Preferences.Fixation_CumCraving"
                    or "ShameAndDesire.Exposure.Fixation_SeeLover" or "ShameAndDesire.Exposure.Fixation_SeeAnyone"
                    or "ShameAndDesire.Fixation_HeadDuty" or "ShameAndDesire.Fixation_HeadWin"))
                    return Record.Capture(source);
                if (Get<bool>(source, "ended") || For(Get<Def>(source, "def")?.defName) is not { } goal)
                    return null;
                goal.startTick = Get<int>(source, "startTick");
                goal.deadlineTick = Get<int>(source, "deadlineTick");
                goal.durationTicks = Get<int>(source, "durationTicks");
                goal.toldStage = Get<int>(source, "toldStage");
                goal.urge = Get<float>(source, "urge");
                goal.finishQuality = Get<float>(source, "finishQuality");
                goal.Read(source);
                var record = new Record { value = goal };
                record.People.Add(Get<Pawn>(source, "pawn")?.thingIDNumber ?? -1);
                record.People.Add(Get<Pawn>(source, "target")?.thingIDNumber ?? -1);
                return record;
            }

            public object Restore(List<int> people, Func<int, Pawn> resolve)
            {
                if (people?.Count != 2 || GoalType is not { } type
                    || GenDefDatabase.GetDefSilentFail(SD("FixationDef"), Definition, false) is not Def def)
                    return null;
                var goal = Activator.CreateInstance(type);
                Set(goal, "def", def);
                Set(goal, "pawn", resolve(people[0]));
                Set(goal, "target", resolve(people[1]));
                Set(goal, "startTick", startTick);
                Set(goal, "deadlineTick", deadlineTick);
                Set(goal, "durationTicks", durationTicks);
                Set(goal, "toldStage", toldStage);
                Set(goal, "urge", urge);
                Set(goal, "finishQuality", finishQuality);
                Apply(goal);
                return goal;
            }
        }

        private string themeOwner;
        private Preferences preferences;

        private void ExposeThemes()
        {
            Scribe_Values.Look(ref themeOwner, "themeOwner");
            if (harem != null || Scribe.mode != LoadSaveMode.Saving)
                Scribe_Deep.Look(ref harem, "haremV1");
            if (infidelity != null || Scribe.mode != LoadSaveMode.Saving)
                Scribe_Deep.Look(ref infidelity, "infidelityV1");
            if (exposure != null || Scribe.mode != LoadSaveMode.Saving)
                Scribe_Deep.Look(ref exposure, "exposureV1");
            if (preferences != null || Scribe.mode != LoadSaveMode.Saving)
                Scribe_Deep.Look(ref preferences, "preferencesV1");
        }

        private static object ExistingTheme(object data, Type type)
        {
            if (type != null && Get<IList>(data, "themeData") is { } entries)
                foreach (var item in entries)
                    if (type.IsInstanceOfType(item))
                        return item;
            return null;
        }

        private static void ReplaceTheme(object data, Type type, object replacement, Action initialize = null)
        {
            var entries = Get<IList>(data, "themeData");
            var previous = entries.Cast<object>().ToList();
            int slot = previous.FindIndex(type.IsInstanceOfType);
            try
            {
                for (int i = entries.Count - 1; i >= 0; i--)
                    if (type.IsInstanceOfType(entries[i]))
                        entries.RemoveAt(i);
                if (replacement != null)
                    entries.Insert(slot < 0 ? entries.Count : slot, replacement);
                initialize?.Invoke();
            }
            catch
            {
                entries.Clear();
                foreach (var item in previous)
                    entries.Add(item);
                throw;
            }
        }

        private static string StackKey(int id) => "AC2Stack_" + id;

        private void CaptureThemes(Pawn pawn, object data, ShameAndDesireMemory previous, Hediff_RemoteStack remote)
        {
            var type = Preferences.Type;
            var prior = previous;
            if (remote != null)
            {
                var source = remote.Source == null ? null : Get<NeuralData>(remote.Source, "neuralData");
                if (source?.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault() is { } entry
                    && HostMemory(remote)?.MatchesCast(remote, entry) == true)
                    prior = entry.memories as ShameAndDesireMemory;
            }
            else if (prior?.BelongsTo(pawn) != true)
            {
                prior = pawn.HasNeuralStack(out var stack) ? Get<NeuralData>(stack, "neuralData")?.modCompatibilityEntries?
                    .OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault()?.memories as ShameAndDesireMemory : null;
                if (prior?.BelongsTo(pawn) != true)
                    prior = null;
            }

            CaptureExposure(pawn, data, prior?.exposure);
            CaptureInfidelity(pawn, data, prior?.infidelity);
            CaptureHarem(pawn, data, prior?.harem, remote != null);
            if (harem?.pending == true && active == null && prior?.active?.value is DutyGoal)
                active = prior.active.DetachedCopy();
            if (type == null && prior?.preferences == null)
                return;
            themeOwner = pawn.GetUniqueLoadID();
            if (prior?.preferences is { } saved && (type == null || saved.pending))
            {
                preferences = saved.Copy();
                preferences.pending = true;
            }
            else if (ExistingTheme(data, type) is { } live)
                preferences = Preferences.Capture(live, themeOwner);
        }

        internal bool ThemesPending => preferences?.pending == true && Preferences.Type != null
            || exposure?.pending == true && ExposureOn
            || infidelity?.pending == true && InfidelityType != null
            || harem?.pending == true && HaremOn;

        internal bool ResumeThemes(Pawn pawn, object data, bool projection = false)
        {
            if (!ThemesPending || !projection && !BelongsTo(pawn) || pawn.Dead || pawn.IsEmptySleeve()
                || pawn.IsDummyPawn() || !Allowed(pawn) || Get<Pawn>(data, "pawn") != pawn)
                return true;
            try
            {
                if (preferences?.pending == true && Preferences.Type != null)
                    RestorePreferences(data, pawn);
                if (exposure?.pending == true && ExposureOn)
                    RestoreExposure(pawn, data);
                if (infidelity?.pending == true && InfidelityType != null)
                    RestoreInfidelity(data, new Transfer(owner, pawn, false, needlecast: projection));
                if (harem?.pending == true && HaremOn)
                {
                    var transfer = new Transfer(owner, pawn, false, needlecast: projection);
                    RestoreHarem(data, transfer);
                    if (active?.value is DutyGoal && Get<object>(data, "active") == null
                        && active.Restore(transfer.Resolve) is { } duty && ValidFixation(data, duty, active.HadTarget))
                        Set(data, "active", duty);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[Altered Carbon] Could not resume Shame & Desire themes: " + ex, 5402172);
                return false;
            }
        }
    }
}
