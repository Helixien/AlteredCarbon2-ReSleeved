using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace PawnSnapshot
{
    public class VanillaAnomalyInsanityCompatibilityEntry : ModCompatibilityEntry
    {
        public VanillaAnomalyInsanityCompatibilityEntry() { }

        public VanillaAnomalyInsanityCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public bool shouldBeVisible;
        public List<IExposable> records = new List<IExposable>();
        public HashSet<Pawn> killedShamblers = new HashSet<Pawn>();
        public TraitDef rehumanizedTrait;
        public float curLevel;
        // False when the pawn had no sanity need, or the entry was created without fetching (e.g. the mod was added
        // to an existing save). SetData then leaves the new pawn's need alone instead of setting it to 0.
        public bool hasData;

        public override void FetchData(Pawn pawn)
        {
            var need = pawn.needs?.TryGetNeed<VAEInsanity.Need_Sanity>();
            hasData = need != null;
            if (need != null)
            {
                shouldBeVisible = need.shouldBeVisible;
                records = need.records.Cast<IExposable>().ToList();
                killedShamblers = need.killedShamblers != null ? new HashSet<Pawn>(need.killedShamblers) : new HashSet<Pawn>();
                rehumanizedTrait = need.rehumanizedTrait;
                curLevel = need.CurLevel;
            }
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            var need = pawn.needs?.TryGetNeed<VAEInsanity.Need_Sanity>();
            if (hasData && need != null)
            {
                need.shouldBeVisible = shouldBeVisible;
                need.records = records.Cast<VAEInsanity.SanityChangeRecord>().ToList();
                need.killedShamblers = new HashSet<Pawn>(killedShamblers);
                need.rehumanizedTrait = rehumanizedTrait;
                need.CurLevel = curLevel;
            }
        }

        public override void RemoveStaleReferences()
        {
            killedShamblers?.RemoveWhere(pawn => pawn == null || pawn.Discarded);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref shouldBeVisible, "shouldBeVisible");
            Scribe_Values.Look(ref curLevel, "curLevel");
            // Entries saved before this field existed were fetched, so they default to true.
            Scribe_Values.Look(ref hasData, "hasData", true);
            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            Scribe_Collections.Look(ref killedShamblers, "killedShamblers", LookMode.Reference);
            Scribe_Defs.Look(ref rehumanizedTrait, "rehumanizedTrait");
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var otherData = (other as VanillaAnomalyInsanityCompatibilityEntry);
            hasData = otherData.hasData;
            curLevel = otherData.curLevel;
            shouldBeVisible = otherData.shouldBeVisible;
            records = otherData.records.CopyList();
            killedShamblers = otherData.killedShamblers != null ? new HashSet<Pawn>(otherData.killedShamblers) : new HashSet<Pawn>();
            rehumanizedTrait = otherData.rehumanizedTrait;
        }
    }
}
