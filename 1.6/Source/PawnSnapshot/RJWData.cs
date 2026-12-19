using Verse;

namespace PawnSnapshot
{
    public enum OrientationAC
    {
        None,
        Asexual,
        Pansexual,
        Heterosexual,
        MostlyHeterosexual,
        LeaningHeterosexual,
        Bisexual,
        LeaningHomosexual,
        MostlyHomosexual,
        Homosexual
    }
    public class RJWData : IExposable
    {
        public bool Comfort = false;
        public bool Service = false;
        public bool Breeding = false;
        public bool Milking = false;
        public bool Hero = false;
        public bool Ironman = false;
        public string HeroOwner = "";
        public bool BreedingAnimal = false;
        public bool CanChangeDesignationColonist = false;
        public bool CanChangeDesignationPrisoner = false;
        public bool CanDesignateService = false;
        public bool CanDesignateMilking = false;
        public bool CanDesignateComfort = false;
        public bool CanDesignateBreedingAnimal = false;
        public bool CanDesignateBreeding = false;
        public bool CanDesignateHero = false;
        public bool ShowRMB_Menu = false;
        // RJW's isSlime, isDemon, oviPregnancy and raceSexDrive aren't stored: RJW sets them from the body's race.
        // Null when no orientation was captured (data saved before it was stored, or the pawn had no CompRJW),
        // so restoring keeps the body's own, while a captured None is still restored.
        public OrientationAC? orientation;
        public int NextHookupTick;

        // All fields are values or strings, so a shallow copy is enough.
        public RJWData Copy() => (RJWData)MemberwiseClone();

        public void ExposeData()
        {
            Scribe_Values.Look(ref Comfort, "Comfort", false, true);
            Scribe_Values.Look(ref Service, "Service", false, true);
            Scribe_Values.Look(ref Breeding, "Breeding", false, true);
            Scribe_Values.Look(ref Milking, "Milking", false, true);
            Scribe_Values.Look(ref Hero, "Hero", false, true);
            Scribe_Values.Look(ref Ironman, "Ironman", false, true);
            Scribe_Values.Look(ref HeroOwner, "HeroOwner", "", true);
            Scribe_Values.Look(ref BreedingAnimal, "BreedingAnimal", false, true);
            Scribe_Values.Look(ref CanChangeDesignationColonist, "CanChangeDesignationColonist", false, true);
            Scribe_Values.Look(ref CanChangeDesignationPrisoner, "CanChangeDesignationPrisoner", false, true);
            Scribe_Values.Look(ref CanDesignateService, "CanDesignateService", false, true);
            Scribe_Values.Look(ref CanDesignateMilking, "CanDesignateMilking", false, true);
            Scribe_Values.Look(ref CanDesignateComfort, "CanDesignateComfort", false, true);
            Scribe_Values.Look(ref CanDesignateBreedingAnimal, "CanDesignateBreedingAnimal", false, true);
            Scribe_Values.Look(ref CanDesignateBreeding, "CanDesignateBreeding", false, true);
            Scribe_Values.Look(ref CanDesignateHero, "CanDesignateHero", false, true);
            Scribe_Values.Look(ref ShowRMB_Menu, "ShowRMB_Menu", false, true);
            Scribe_Values.Look(ref orientation, "orientation");
            Scribe_Values.Look(ref NextHookupTick, "NextHookupTick");
        }
    }
}
