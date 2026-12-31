using RimWorld;
using Verse;

namespace AlteredCarbon;

// What a pawn owned when a needlecast started. This isn't a copy of Pawn_Ownership, since loading one of those
// claims its bed, grave and throne again, even though they may belong to someone else during the needlecast.
// The names match the ones saved by Pawn_Ownership, which was used here before.
public class StoredOwnership : IExposable
{
    private Building_Bed bed;
    private Building_Throne throne;
    private Building meditationSpot;
    private Building_Bed deathrestCasket;

    public StoredOwnership()
    {
    }

    public StoredOwnership(Pawn_Ownership ownership)
    {
        bed = ownership.OwnedBed;
        throne = ownership.AssignedThrone;
        meditationSpot = ownership.AssignedMeditationSpot;
        deathrestCasket = ownership.AssignedDeathrestCasket;
    }

    public void ClaimFor(Pawn_Ownership ownership)
    {
        ClearDestroyed();
        if (bed != null)
            ownership.ClaimBedIfNonMedical(bed);
        if (throne != null)
            ownership.ClaimThrone(throne);
        if (meditationSpot != null)
            ownership.ClaimMeditationSpot(meditationSpot);
        if (deathrestCasket != null)
            ownership.ClaimDeathrestCasket(deathrestCasket);
    }

    public void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
            ClearDestroyed();
        Scribe_References.Look(ref bed, "ownedBed");
        Scribe_References.Look(ref throne, "assignedThrone");
        Scribe_References.Look(ref meditationSpot, "assignedMeditationSpot");
        Scribe_References.Look(ref deathrestCasket, "assignedDeathrestCasket");
    }

    // Nothing else tells us when one of these is destroyed during the needlecast.
    private void ClearDestroyed()
    {
        if (bed is { Destroyed: true })
            bed = null;
        if (throne is { Destroyed: true })
            throne = null;
        if (meditationSpot is { Destroyed: true })
            meditationSpot = null;
        if (deathrestCasket is { Destroyed: true })
            deathrestCasket = null;
    }
}