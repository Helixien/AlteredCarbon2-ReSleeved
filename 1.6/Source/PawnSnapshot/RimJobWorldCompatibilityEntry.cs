using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace PawnSnapshot
{
    public class RimJobWorldCompatibilityEntry : ModCompatibilityEntry
    {
        private RJWData rjwData;
        // The FeelingBroken hediff. The severity is 0 if the pawn didn't have it, and null in snapshots taken before it was
        // stored. The age is needed too, since it decides how fast the severity changes.
        private float? brokenSeverity;
        private int brokenAgeTicks;

        // A Hero must be unique per owner and listed in DesignatorsData.rjwHero. A restore that can't update
        // other pawns and that list, such as a dummy pawn or a needlecaster's body synced while the mind is in
        // another body, leaves the body's own Hero status as it is.
        private static readonly HashSet<string> HeroFields =
        [
            nameof(RJWData.Hero),
            nameof(RJWData.HeroOwner),
            nameof(RJWData.Ironman),
        ];

        public RimJobWorldCompatibilityEntry() { }

        public RimJobWorldCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            var previous = rjwData;
            rjwData = GetRjwData(pawn);
            if (pawn.Dead)
                CopyHeroStatus(previous);
            FetchFeelingBroken(pawn);
        }

        // RJW takes Hero from a dead pawn as soon as its permissions are next updated, which can happen while the pawn is
        // still being killed.
        public override void CaptureLostOnDeath(Pawn pawn)
        {
            var current = GetRjwData(pawn);
            // Nothing is stored yet if RJW was added to an existing save.
            rjwData ??= current;
            CopyHeroStatus(current);
        }

        public override void CopyLostOnDeath(ModCompatibilityEntry other)
        {
            CopyHeroStatus(((RimJobWorldCompatibilityEntry)other).rjwData);
        }

        private void CopyHeroStatus(RJWData source)
        {
            if (rjwData == null || source == null)
                return;

            rjwData.Hero = source.Hero;
            rjwData.HeroOwner = source.HeroOwner;
            rjwData.Ironman = source.Ironman;
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (rjwData != null)
            {
                SetRjwData(pawn, rjwData, options.ChangeGlobalState);
            }
            if (brokenSeverity is { } severity)
            {
                SetFeelingBroken(pawn, severity);
            }
        }

        private void FetchFeelingBroken(Pawn pawn)
        {
            var hediff = pawn.health.hediffSet.GetFirstHediffOfDef(rjw.xxx.feelingBroken);
            brokenSeverity = hediff?.Severity ?? 0f;
            brokenAgeTicks = hediff?.ageTicks ?? 0;
        }

        private void SetFeelingBroken(Pawn pawn, float severity)
        {
            var hediff = pawn.health.hediffSet.GetFirstHediffOfDef(rjw.xxx.feelingBroken);
            if (severity <= 0f)
            {
                if (hediff != null)
                    pawn.health.RemoveHediff(hediff);
                return;
            }

            // Changed in place if the body already has it, since adding another one would merge their severities.
            var isNew = hediff == null;
            hediff ??= HediffMaker.MakeHediff(rjw.xxx.feelingBroken, pawn);
            hediff.ageTicks = brokenAgeTicks;
            hediff.Severity = severity;
            if (isNew)
                pawn.health.AddHediff(hediff);
        }

        private RJWData GetRjwData(Pawn pawn)
        {
            RJWData rjwData = null;
            try
            {
                rjwData = new RJWData();
                rjw.PawnData pawnData = rjw.PawnExtensions.GetRJWPawnData(pawn);
                if (pawnData != null)
                {
                    foreach (FieldInfo fieldInfo in typeof(rjw.PawnData).GetFields())
                    {
                        try
                        {
                            FieldInfo newField = rjwData.GetType().GetField(fieldInfo.Name);
                            newField.SetValue(rjwData, fieldInfo.GetValue(pawnData));
                        }
                        catch { }
                    }
                }

                rjw.CompRJW comp = ThingCompUtility.TryGetComp<rjw.CompRJW>(pawn);
                if (comp != null)
                {
                    if (rjwData is null)
                    {
                        rjwData = new RJWData();
                    }
                    rjwData.orientation = (OrientationAC)(int)comp.orientation;
                    rjwData.NextHookupTick = comp.NextHookupTick;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Error getting RJW data: " + ex.ToString());
            }
            return rjwData;
        }

        private void SetRjwData(Pawn pawn, RJWData rjwData, bool changeGlobalState)
        {
            try
            {
                rjw.PawnData pawnData = rjw.PawnExtensions.GetRJWPawnData(pawn);
                if (pawnData != null)
                {
                    foreach (FieldInfo fieldInfo in typeof(RJWData).GetFields())
                    {
                        if (!changeGlobalState && HeroFields.Contains(fieldInfo.Name))
                        {
                            continue;
                        }
                        try
                        {
                            FieldInfo newField = pawnData.GetType().GetField(fieldInfo.Name);
                            newField.SetValue(pawnData, fieldInfo.GetValue(rjwData));
                        }
                        catch { }
                    }
                    if (changeGlobalState)
                    {
                        UpdateHeroDesignations(pawn);
                    }
                }

                rjw.CompRJW comp = ThingCompUtility.TryGetComp<rjw.CompRJW>(pawn);
                if (comp != null)
                {
                    // Data without an orientation keeps the body's own.
                    if (rjwData.orientation.HasValue)
                    {
                        comp.orientation = (rjw.Orientation)(int)rjwData.orientation.Value;
                    }
                    comp.NextHookupTick = rjwData.NextHookupTick;
                }
            }
            catch (Exception e)
            {
                Log.Error("Error setting RJW data: " + e.ToString());
            }
        }

        // RJW allows one Hero per owner (each player in Multiplayer), and tracks them in DesignatorsData.rjwHero
        // as well as the Hero flag. This keeps both in step the way RJW's own designation methods do, without
        // calling them, since they are sync methods.
        private static void UpdateHeroDesignations(Pawn pawn)
        {
            rjw.PawnData pawnData = rjw.PawnExtensions.GetRJWPawnData(pawn);
            if (pawnData == null)
            {
                return;
            }
            if (!pawnData.Hero)
            {
                rjw.DesignatorsData.rjwHero.Remove(pawn);
                return;
            }

            // The list holds every Hero RJW knows about, wherever they are. Living pawns are checked too, in case
            // a Hero flag was set without the list, so pawns away from the maps (e.g. on a quest) are covered.
            HashSet<Pawn> candidates = [.. rjw.DesignatorsData.rjwHero];
            candidates.UnionWith(PawnsFinder.AllMapsWorldAndTemporary_Alive);
            foreach (Pawn otherPawn in candidates)
            {
                if (otherPawn == pawn)
                {
                    continue;
                }
                rjw.PawnData otherPawnData = rjw.PawnExtensions.GetRJWPawnData(otherPawn);
                if (otherPawnData != null && otherPawnData.Hero && SameHeroOwner(otherPawnData.HeroOwner, pawnData.HeroOwner))
                {
                    otherPawnData.Hero = false;
                    rjw.DesignatorsData.rjwHero.Remove(otherPawn);
                }
            }
            rjw.DesignatorsData.rjwHero.AddDistinct(pawn);
        }

        // Outside Multiplayer RJW stores "Player" as the owner, and treats a missing one the same way.
        private static bool SameHeroOwner(string first, string second)
        {
            return NormalizeHeroOwner(first) == NormalizeHeroOwner(second);
        }

        private static string NormalizeHeroOwner(string owner)
        {
            if (owner.NullOrEmpty())
            {
                return "Player";
            }
            return owner;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref rjwData, "rjwData");
            Scribe_Values.Look(ref brokenSeverity, "brokenSeverity");
            Scribe_Values.Look(ref brokenAgeTicks, "brokenAgeTicks");
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var otherEntry = (RimJobWorldCompatibilityEntry)other;
            rjwData = otherEntry.rjwData?.Copy();
            brokenSeverity = otherEntry.brokenSeverity;
            brokenAgeTicks = otherEntry.brokenAgeTicks;
        }
    }
}
