using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
    public sealed class IntimacyCompatibilityEntry : ModCompatibilityEntry
    {
        private static NeedDef Intimacy => DefDatabase<NeedDef>.GetNamedSilentFail("SEX_Intimacy");
        private static InventoryStockGroupDef Contraceptives => DefDatabase<InventoryStockGroupDef>.GetNamedSilentFail("SEX_Contraceptives");
        private float level = -1f;
        private int canLovinTick = -1;
        private int contraceptiveCount = -1;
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

            canLovinTick = pawn.mindState?.canLovinTick > Find.TickManager.TicksGame ? pawn.mindState.canLovinTick : -1;
            if (pawn.inventoryStock is { } stock && Contraceptives is { } group)
            {
                contraceptiveCount = stock.stockEntries.TryGetValue(group, out var item) && item?.thingDef != null ? item.count : 0;
            }
            if (Intimacy is NeedDef def && pawn.needs?.TryGetNeed(def) is Need need)
            {
                level = need.CurLevel;
            }
        }

        public void RestoreCooldown(Pawn pawn)
        {
            if (!pawn.Dead && pawn.mindState != null && canLovinTick > Find.TickManager.TicksGame)
            {
                pawn.mindState.canLovinTick = canLovinTick;
            }
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (pawn.Dead)
                return;

            RestoreCooldown(pawn);
            if (contraceptiveCount >= 0 && pawn.inventoryStock is { } stock && Contraceptives is { } group
                && (contraceptiveCount > 0 || stock.stockEntries.ContainsKey(group)))
            {
                if (contraceptiveCount > 0)
                    stock.SetThingForGroup(group, group.DefaultThingDef);
                stock.SetCountForGroup(group, contraceptiveCount);
            }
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
            canLovinTick = source.canLovinTick;
            contraceptiveCount = source.contraceptiveCount;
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
            if (contraceptiveCount < 0)
                contraceptiveCount = source.contraceptiveCount;
        }

        public override void RemoveStaleReferences()
        {
            rejections?.RemoveAll(r => r?.partner == null || r.partner.Discarded);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref level, "level", -1f);
            Scribe_Values.Look(ref canLovinTick, "canLovinTick", -1);
            Scribe_Values.Look(ref contraceptiveCount, "contraceptiveCount", -1);
            Scribe_Collections.Look(ref rejections, "rejections", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                RemoveStaleReferences();
        }
    }
}
