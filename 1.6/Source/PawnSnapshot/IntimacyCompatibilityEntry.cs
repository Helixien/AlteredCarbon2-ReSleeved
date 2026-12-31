using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
    public sealed class IntimacyCompatibilityEntry : ModCompatibilityEntry
    {
        private static NeedDef Intimacy => DefDatabase<NeedDef>.GetNamedSilentFail("SEX_Intimacy");
        private float level = -1f;
        public bool HasLevel => level >= 0f;
        public List<Rejection> rejections;

        public sealed class Rejection : IExposable
        {
            public Thing partner;
            public int tick;
            public bool initiated;

            public void ExposeData()
            {
                Scribe_References.Look(ref partner, "partner", saveDestroyedThings: true);
                Scribe_Values.Look(ref tick, "tick");
                Scribe_Values.Look(ref initiated, "initiated");
            }
        }

        public IntimacyCompatibilityEntry() { }

        public IntimacyCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            if (pawn.Dead)
                return;

            if (Intimacy is NeedDef def && pawn.needs?.TryGetNeed(def) is Need need)
            {
                level = need.CurLevel;
            }
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (pawn.Dead)
                return;

            if (HasLevel)
                RestoreLevel(pawn);
        }

        public void RestoreLevel(Pawn pawn)
        {
            var def = Intimacy;
            if (def == null || pawn.needs == null)
                return;

            var need = pawn.needs.TryGetNeed(def);
            if (pawn.needs.ShouldHaveNeed(def) != (need != null))
            {
                pawn.needs.AddOrRemoveNeedsAsAppropriate();
                need = pawn.needs.TryGetNeed(def);
            }
            else if (!HasLevel)
            {
                need?.SetInitialLevel();
            }
            if (need == null)
                return;

            if (HasLevel)
                need.CurLevel = level;
            else
                level = need.CurLevel;
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var source = (IntimacyCompatibilityEntry)other;
            level = source.level;
            rejections = source.rejections?.ConvertAll(r => new Rejection
            {
                partner = r.partner,
                tick = r.tick,
                initiated = r.initiated
            });
        }

        public void RecoverFrom(IntimacyCompatibilityEntry source, bool fromCorpse)
        {
            if (fromCorpse)
            {
                CopyFrom(source);
                return;
            }
            if (!HasLevel)
                level = source.level;
        }

        public override void RemoveStaleReferences()
        {
            rejections?.RemoveAll(r => r?.partner == null || r.partner.Discarded);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref level, "level", -1f);
            Scribe_Collections.Look(ref rejections, "rejections", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                RemoveStaleReferences();
        }
    }
}
