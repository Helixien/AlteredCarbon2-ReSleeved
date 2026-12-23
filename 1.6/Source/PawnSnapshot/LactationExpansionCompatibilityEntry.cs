using System.Reflection;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
    public sealed class LactationExpansionCompatibilityEntry : ModCompatibilityEntry
    {
        private static FieldInfo allowMilkingField;
        private bool? allowMilking;

        public LactationExpansionCompatibilityEntry() { }

        public LactationExpansionCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        private static HediffComp Toggle(Pawn pawn)
        {
            if (!ModsConfig.BiotechActive || pawn.health?.hediffSet.GetFirstHediffOfDef(HediffDefOf.Lactating) is not HediffWithComps lactating)
                return null;

            var toggle = lactating.comps?.Find(comp => comp.GetType().FullName == "EuterpeMilkyTitfuck.HediffComp_SelfMilkingToggle");
            if (toggle == null)
                return null;

            allowMilkingField ??= toggle.GetType().GetField("allowMilking");
            return allowMilkingField?.FieldType == typeof(bool) ? toggle : null;
        }

        public override void FetchData(Pawn pawn)
        {
            if (Toggle(pawn) is { } toggle)
                allowMilking = (bool)allowMilkingField.GetValue(toggle);
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (!options.IsDummyRestoration && (options.ChangeGlobalState || allowMilking.HasValue))
                RestorePermission(pawn);
        }

        public void RestorePermission(Pawn pawn)
        {
            if (Toggle(pawn) is { } toggle)
                allowMilkingField.SetValue(toggle, allowMilking ?? false);
        }

        public void RecoverFrom(LactationExpansionCompatibilityEntry source)
        {
            allowMilking ??= source?.allowMilking;
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            allowMilking = ((LactationExpansionCompatibilityEntry)other).allowMilking;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref allowMilking, "allowMilking");
        }
    }
}
