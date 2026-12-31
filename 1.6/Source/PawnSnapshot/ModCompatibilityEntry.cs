using Verse;

namespace PawnSnapshot
{
    public abstract class ModCompatibilityEntry : IExposable
    {
        public bool isActive;
        public string modIdentifier;
        public ModCompatibilityEntry() { }
        public ModCompatibilityEntry(string modIdentifier)
        {
            isActive = ModLister.AnyModActiveNoSuffix([modIdentifier]);
            this.modIdentifier = modIdentifier;
        }

        public abstract void FetchData(Pawn pawn);
        public abstract void SetData(Pawn pawn, PawnRestoreOptions options);
        public abstract void CopyFrom(ModCompatibilityEntry other);

        // For data that belongs to the body instead of the mind. Only called when the body is captured or restored too,
        // so a mind that's captured again from another body keeps the data of its original one.
        public virtual void FetchBodyData(Pawn pawn) { }
        public virtual void SetBodyData(Pawn pawn) { }

        // For data that's lost, or cleared by its mod, when the pawn dies. CaptureLostOnDeath is called right before the death.
        // FetchData can still be called for the corpse afterwards, and should then keep this data as it was.
        // CopyLostOnDeath takes it from another snapshot of the same mind.
        public virtual void CaptureLostOnDeath(Pawn pawn) { }
        public virtual void CopyLostOnDeath(ModCompatibilityEntry other) { }

        // Called before the snapshot is saved or restored onto a pawn. Entries that store references to objects that can
        // be deleted or discarded, such as pawns, should remove the ones that are no longer part of the game here.
        public virtual void RemoveStaleReferences() { }

        public virtual void ExposeData()
        {
            Scribe_Values.Look(ref modIdentifier, "modIdentifier");
            isActive = ModLister.AnyModActiveNoSuffix([modIdentifier]);
        }
    }
}
