using System;
using Verse;

namespace PawnSnapshot
{
    public sealed class ShameAndDesireCompatibilityEntry : ModCompatibilityEntry
    {
        private string tracks;
        private string ladders;
        private string acts;
        private string wishes;
        private string quirks;
        private int pendingPawnId = -1;
        public IExposable memories;
        public bool duplicate;
        public bool HasProfile => tracks != null;
        public bool Pending => pendingPawnId != -1;

        public ShameAndDesireCompatibilityEntry() { }

        public ShameAndDesireCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            if (pawn.Dead || pendingPawnId == pawn.thingIDNumber)
                return;

            try
            {
                if (!ShameAndDesire.Allowed(pawn) || ShameAndDesire.Find(pawn) == null)
                    return;

                var capturedQuirks = ShameAndDesire.CaptureQuirks(pawn);
                var capturedTracks = ShameAndDesire.Tracks.write(pawn);
                var capturedLadders = ShameAndDesire.Ladders.write(pawn);
                var capturedActs = ShameAndDesire.Acts.write(pawn);
                var capturedWishes = ShameAndDesire.Wishes.write(pawn);

                pendingPawnId = -1;
                quirks = capturedQuirks;
                tracks = capturedTracks;
                ladders = capturedLadders;
                acts = capturedActs;
                wishes = capturedWishes;
            }
            catch (Exception exception)
            {
                Log.WarningOnce("[Altered Carbon] Could not capture Shame & Desire data: " + exception, 5402160);
            }
        }

        public void ClearForEmptySleeve()
        {
            pendingPawnId = -1;
            tracks = ladders = acts = wishes = quirks = string.Empty;
            duplicate = false;
            memories = null;
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (tracks == null || pawn.Dead || options.IsDummyRestoration || !options.ChangeGlobalState)
                return;

            Restore(pawn);
        }

        public void RestoreIfPending(Pawn pawn)
        {
            if (pendingPawnId == pawn.thingIDNumber)
                Restore(pawn);
        }

        private void Restore(Pawn pawn)
        {
            pendingPawnId = -1;
            try
            {
                if (!ShameAndDesire.Allowed(pawn))
                {
                    pendingPawnId = pawn.thingIDNumber;
                    return;
                }

                var data = ShameAndDesire.For(pawn);
                if (data == null)
                {
                    pendingPawnId = pawn.thingIDNumber;
                    return;
                }

                ShameAndDesire.RestoreQuirks(pawn, data, quirks);
                ShameAndDesire.ClearProgress(data);
                ShameAndDesire.Tracks.read(pawn, tracks);
                ShameAndDesire.Ladders.read(pawn, ladders);
                ShameAndDesire.Acts.read(pawn, acts);
                ShameAndDesire.Wishes.read(pawn, wishes);
            }
            catch (Exception exception)
            {
                Log.WarningOnce("[Altered Carbon] Could not restore Shame & Desire data: " + exception, 5402161);
            }
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var source = (ShameAndDesireCompatibilityEntry)other;
            pendingPawnId = -1;
            memories = source.memories is ICloneable stored ? (IExposable)stored.Clone() : source.memories;
            duplicate = source.duplicate;
            tracks = source.tracks;
            ladders = source.ladders;
            acts = source.acts;
            wishes = source.wishes;
            quirks = source.quirks;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref tracks, "tracks");
            Scribe_Values.Look(ref ladders, "ladders");
            Scribe_Values.Look(ref acts, "acts");
            Scribe_Values.Look(ref wishes, "wishes");
            Scribe_Values.Look(ref quirks, "quirks");
            Scribe_Values.Look(ref pendingPawnId, "pendingPawnId", -1);
            if (isActive)
            {
                Scribe_Deep.Look(ref memories, "memories");
                Scribe_Values.Look(ref duplicate, "duplicate");
            }
        }
    }
}
