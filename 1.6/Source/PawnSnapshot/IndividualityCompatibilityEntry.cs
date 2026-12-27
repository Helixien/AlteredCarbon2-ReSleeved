using Verse;

namespace PawnSnapshot
{
    public class IndividualityCompatibilityEntry : ModCompatibilityEntry
    {
        private int sexuality = -1;
        private float romanceFactor = -1;
        // These belong to the body. The psychic factor replaces the psychic sensitivity trait, and the weight depends on
        // the body type. The defaults are the values Individuality uses for ones that aren't set yet.
        private const int UnsetBodyWeight = -29;
        private const float UnsetPsychicFactor = -2f;
        private int bodyWeight = UnsetBodyWeight;
        private float psychicFactor = UnsetPsychicFactor;
        public IndividualityCompatibilityEntry() { }

        public IndividualityCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            sexuality = GetSyrTraitsSexuality(pawn);
            romanceFactor = GetSyrTraitsRomanceFactor(pawn);
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            // -1 means nothing was fetched (no comp, or the entry was created without fetching), so the new pawn's
            // own values are kept.
            if (sexuality >= 0)
                SetSyrTraitsSexuality(pawn, sexuality);
            if (romanceFactor >= 0f)
                SetSyrTraitsRomanceFactor(pawn, romanceFactor);
        }

        public override void FetchBodyData(Pawn pawn)
        {
            var comp = pawn.TryGetComp<SyrTraits.CompIndividuality>();
            if (comp != null)
            {
                bodyWeight = comp.BodyWeight;
                psychicFactor = comp.PsychicFactor;
            }
        }

        public override void SetBodyData(Pawn pawn)
        {
            var comp = pawn.TryGetComp<SyrTraits.CompIndividuality>();
            if (comp != null)
            {
                if (bodyWeight != UnsetBodyWeight)
                    comp.BodyWeight = bodyWeight;
                if (psychicFactor != UnsetPsychicFactor)
                    comp.PsychicFactor = psychicFactor;
            }
        }

        private int GetSyrTraitsSexuality(Pawn pawn)
        {
            SyrTraits.CompIndividuality comp = ThingCompUtility.TryGetComp<SyrTraits.CompIndividuality>(pawn);
            return comp != null ? (int)comp.sexuality : -1;
        }
        private float GetSyrTraitsRomanceFactor(Pawn pawn)
        {
            SyrTraits.CompIndividuality comp = ThingCompUtility.TryGetComp<SyrTraits.CompIndividuality>(pawn);
            return comp != null ? comp.RomanceFactor : -1f;
        }

        private void SetSyrTraitsSexuality(Pawn pawn, int sexuality)
        {
            SyrTraits.CompIndividuality comp = ThingCompUtility.TryGetComp<SyrTraits.CompIndividuality>(pawn);
            if (comp != null)
            {
                comp.sexuality = (SyrTraits.CompIndividuality.Sexuality)sexuality;
            }
        }

        private void SetSyrTraitsRomanceFactor(Pawn pawn, float romanceFactor)
        {
            SyrTraits.CompIndividuality comp = ThingCompUtility.TryGetComp<SyrTraits.CompIndividuality>(pawn);
            if (comp != null)
            {
                comp.RomanceFactor = romanceFactor;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref sexuality, "sexuality", -1);
            Scribe_Values.Look(ref romanceFactor, "romanceFactor", -1f);
            Scribe_Values.Look(ref bodyWeight, "bodyWeight", UnsetBodyWeight);
            Scribe_Values.Look(ref psychicFactor, "psychicFactor", UnsetPsychicFactor);
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var otherData = (other as IndividualityCompatibilityEntry);
            sexuality = otherData.sexuality;
            romanceFactor = otherData.romanceFactor;
            bodyWeight = otherData.bodyWeight;
            psychicFactor = otherData.psychicFactor;
        }
    }
}
