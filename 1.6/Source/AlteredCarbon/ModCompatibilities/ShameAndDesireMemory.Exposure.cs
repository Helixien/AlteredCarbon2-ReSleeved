using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static readonly string[] ExposurePackages = { "eagleowl.sd.exposure" };
        private static bool HasExposure => ModLister.AnyModActiveNoSuffix(ExposurePackages);
        private static bool ExposureOn => HasExposure && SD("Exposure.ExposureDefOf") is { } defs
            && Get<object>(defs, "SD_Exposure") is { } theme && (bool)Property(theme, "IsActive");

        private Exposure exposure;

        private sealed class Exposure : IExposable
        {
            public static readonly Type NudityType = HasExposure
                ? SD("Exposure.ExposureDefOf")?.Assembly.GetType("ShameAndDesire.Exposure.NudityData") : null;
            public float progress, used = -1f, gained;
            public int lastDay, told;
            public bool canCover = true, pending;

            public void ExposeData()
            {
                Scribe_Values.Look(ref progress, "progress");
                Scribe_Values.Look(ref used, "used", -1f);
                Scribe_Values.Look(ref lastDay, "lastDay");
                Scribe_Values.Look(ref gained, "gained");
                Scribe_Values.Look(ref told, "told");
                Scribe_Values.Look(ref canCover, "canCover", true);
                Scribe_Values.Look(ref pending, "pending");
                if (Scribe.mode == LoadSaveMode.LoadingVars && !HasExposure)
                    pending = true;
            }

            public Exposure Copy() => (Exposure)MemberwiseClone();
        }

        private static Hediff Condition(Pawn pawn, string name)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            return def == null ? null : pawn.health?.hediffSet?.GetFirstHediffOfDef(def);
        }

        private static bool HasPersonalThemeState(Pawn pawn)
        {
            int id = pawn.thingIDNumber;
            if (HasExposure && (Condition(pawn, "SD_PrudeBrokenTracker")?.Severity > 0
                || Histories[id] is { } history && !Get<bool>(history, "canCover")))
                return true;
            if (Cooldowns is { } timers)
                foreach (var pair in timers)
                    if (pair.Value > Now && pair.Key.IndexOf(id.ToString(), StringComparison.Ordinal) >= 0
                        && ThemeTimer.Parse(pair.Key) is { Cancel: false } timer && timer.Includes(id))
                        return true;
            return false;
        }

        private void CaptureExposure(Pawn pawn, object data, Exposure prior)
        {
            if (prior != null && (prior.pending || !ExposureOn))
            {
                exposure = prior.Copy();
                exposure.pending = true;
                return;
            }
            if (!HasExposure)
                return;
            var history = Histories[pawn.thingIDNumber];
            exposure = new Exposure
            {
                progress = Condition(pawn, "SD_PrudeBrokenTracker")?.Severity ?? 0f,
                canCover = history == null || Get<bool>(history, "canCover"),
                pending = !ExposureOn
            };
            if (ExistingTheme(data, Exposure.NudityType) is { } nudity)
            {
                exposure.used = Get<float>(nudity, "used");
                exposure.lastDay = Get<int>(nudity, "lastDay");
                exposure.gained = Get<float>(nudity, "gained");
                exposure.told = Get<int>(nudity, "told");
            }
        }

        private static void ForgetWitnesses(int id)
        {
            if (!HasExposure || SD("Exposure.SlipWitnesses") is not { } slips)
                return;
            var seen = Get<Dictionary<int, List<Pawn>>>(slips, "seen");
            seen.Remove(id);
            foreach (var list in seen.Values)
                list?.RemoveAll(witness => witness?.thingIDNumber == id);
        }

        private static void ClearExposure(Pawn pawn)
        {
            if (!HasExposure || pawn.health == null)
                return;
            foreach (var name in new[] { "SD_PrudeBrokenTracker", "SD_CoverBody", "SD_NotCovering", "SD_PrudeDrafted" })
                if (Condition(pawn, name) is { } condition)
                    pawn.health.RemoveHediff(condition);
            if (Histories[pawn.thingIDNumber] is { } history)
                Set(history, "canCover", true);
            if (Condition(pawn, "SD_NipSlip") is not { Severity: > 0f })
                Cooldowns?.Remove("SD.Exposure.SlipNotice." + pawn.thingIDNumber);
        }

        private static bool IsPrude(Pawn pawn) =>
            (bool)SD("Detection.InfoHelper").GetMethod("IsPrude").Invoke(null, new object[] { pawn });

        private void RestoreExposure(Pawn pawn, object data, bool refresh = false)
        {
            if (Exposure.NudityType is { } type && (!refresh || exposure?.pending == true || ExistingTheme(data, type) == null))
            {
                object incoming = null;
                if (exposure is { used: >= 0f })
                {
                    incoming = Activator.CreateInstance(type);
                    Set(incoming, "used", exposure.used);
                    Set(incoming, "lastDay", exposure.lastDay);
                    Set(incoming, "gained", exposure.gained);
                    Set(incoming, "told", exposure.told);
                }
                ReplaceTheme(data, type, incoming);
            }
            if (!ExposureOn)
            {
                if (exposure != null)
                    exposure.pending = true;
                ClearExposure(pawn);
                return;
            }

            bool pending = exposure?.pending == true;
            if (pending)
                exposure.pending = false;
            try
            {
                ClearExposure(pawn);
                SD("Detection.PawnFacts").GetMethod("Forget").Invoke(null, new object[] { pawn });
                var history = Histories[pawn.thingIDNumber];
                if (history == null && exposure?.canCover == false)
                    Histories[pawn.thingIDNumber] = history = Activator.CreateInstance(SD("Detection.PawnHistory"));
                if (history != null)
                    Set(history, "canCover", exposure?.canCover ?? true);
                if (exposure is { progress: > 0f and < 1f } && pawn.health != null && IsPrude(pawn)
                    && DefDatabase<HediffDef>.GetNamedSilentFail("SD_PrudeBrokenTracker") is { } tracker)
                    pawn.health.AddHediff(tracker).Severity = exposure.progress;
                if (pawn.Spawned)
                    SD("Detection.PawnModules").GetMethod("Request").MakeGenericMethod(SD("Exposure.CoverBody"))
                        .Invoke(null, new object[] { pawn, 1 });
            }
            catch
            {
                if (pending)
                    exposure.pending = true;
                throw;
            }
        }

        private sealed class WatchGoal : ThemeGoal
        {
            public bool lover;
            private int level, levelTicks, levelLength, awayTicks;
            private bool repeat, halfSeen, beauty, breasts;

            protected override string Definition => lover ? "SD_Fix_SeeLover" : "SD_Fix_SeeAnyone";
            protected override Type GoalType => HasExposure ? SD(lover ? "Exposure.Fixation_SeeLover" : "Exposure.Fixation_SeeAnyone") : null;

            public override void ExposeData()
            {
                base.ExposeData();
                Scribe_Values.Look(ref lover, "lover", lover, true);
                Scribe_Values.Look(ref level, "level", 1);
                Scribe_Values.Look(ref levelTicks, "levelTicks");
                Scribe_Values.Look(ref levelLength, "levelLength");
                Scribe_Values.Look(ref awayTicks, "awayTicks");
                Scribe_Values.Look(ref repeat, "repeat");
                Scribe_Values.Look(ref halfSeen, "halfSeen");
                Scribe_Values.Look(ref beauty, "beauty");
                Scribe_Values.Look(ref breasts, "breasts");
            }

            protected override void Read(object source)
            {
                level = Get<int>(source, "level");
                levelTicks = Get<int>(source, "levelTicks");
                levelLength = Get<int>(source, "levelLength");
                awayTicks = Get<int>(source, "awayTicks");
                repeat = Get<bool>(source, "repeat");
                halfSeen = Get<bool>(source, "halfSeen");
                beauty = Get<bool>(source, "beauty");
                breasts = Get<bool>(source, "breasts");
            }

            protected override void Apply(object goal)
            {
                Set(goal, "level", level);
                Set(goal, "levelTicks", levelTicks);
                Set(goal, "levelLength", levelLength);
                Set(goal, "awayTicks", awayTicks);
                Set(goal, "repeat", repeat);
                Set(goal, "halfSeen", halfSeen);
                Set(goal, "beauty", beauty);
                Set(goal, "breasts", breasts);
            }
        }

        private static bool Watching(object goal) => goal?.GetType().FullName is
            "ShameAndDesire.Exposure.Fixation_SeeLover" or "ShameAndDesire.Exposure.Fixation_SeeAnyone";

        private static bool ValidWatch(object goal, Pawn pawn, Pawn target)
        {
            if (!ExposureOn || target == null || target.Dead || !PartnerAllowed(target)
                || Get<int>(goal, "level") is < 1 or > 4 || Get<int>(goal, "awayTicks") > 4 * GenDate.TicksPerDay)
                return false;
            return (bool)AccessTools.Method(goal.GetType(), "IsCandidate").Invoke(goal, new object[] { target });
        }

        private static void ClearWatch(object goal, Pawn pawn)
        {
            if (Watching(goal) && Get<Pawn>(goal, "pawn") == pawn)
                AccessTools.Method(goal.GetType(), "ClearThoughts").Invoke(goal, null);
        }
    }
}
