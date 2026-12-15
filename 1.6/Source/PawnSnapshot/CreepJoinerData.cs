using RimWorld;
using Verse;

namespace PawnSnapshot
{
    // Snapshot of a creep joiner's Pawn_CreepJoinerTracker. The form isn't stored, since it's the pawn's kindDef.
    // The arrival state (quest, speaker, spokeToSignal, timeoutAt, entryLordEnded) belongs to the original pawn's
    // arrival quest and lord, so it isn't stored either.
    public class CreepJoinerData : IExposable
    {
        public CreepJoinerBenefitDef benefit;
        public CreepJoinerDownsideDef downside;
        public CreepJoinerAggressiveDef aggressive;
        public CreepJoinerRejectionDef rejection;
        public bool duplicated;
        public int joinedTick;
        public int downsideTriggersAt;
        public int canTriggerDownsideAfter;
        public bool triggeredDownside;
        public bool triggeredAggressive;
        public bool triggeredRejection;
        public bool hasLeft;

        public static CreepJoinerData CaptureFrom(Pawn_CreepJoinerTracker tracker)
        {
            return new CreepJoinerData
            {
                benefit = tracker.benefit,
                downside = tracker.downside,
                aggressive = tracker.aggressive,
                rejection = tracker.rejection,
                duplicated = tracker.duplicated,
                joinedTick = tracker.joinedTick,
                downsideTriggersAt = tracker.downsideTriggersAt,
                canTriggerDownsideAfter = tracker.canTriggerDownsideAfter,
                triggeredDownside = tracker.triggeredDownside,
                triggeredAggressive = tracker.triggeredAggressive,
                triggeredRejection = tracker.triggeredRejection,
                hasLeft = tracker.hasLeft,
            };
        }

        public void RestoreTo(Pawn_CreepJoinerTracker tracker)
        {
            tracker.benefit = benefit;
            tracker.downside = downside;
            tracker.aggressive = aggressive;
            tracker.rejection = rejection;
            tracker.duplicated = duplicated;
            tracker.joinedTick = joinedTick;
            tracker.downsideTriggersAt = downsideTriggersAt;
            tracker.canTriggerDownsideAfter = canTriggerDownsideAfter;
            tracker.triggeredDownside = triggeredDownside;
            tracker.triggeredAggressive = triggeredAggressive;
            tracker.triggeredRejection = triggeredRejection;
            tracker.hasLeft = hasLeft;
            // The workers are created from the defs and cached, so drop any created for the tracker's previous defs.
            tracker.downsideWorkerInt = null;
            tracker.aggressiveWorkerInt = null;
            tracker.rejectionWorkerInt = null;
        }

        public CreepJoinerData Copy()
        {
            return (CreepJoinerData)MemberwiseClone();
        }

        public void ExposeData()
        {
            Scribe_Defs.Look(ref benefit, "benefit");
            Scribe_Defs.Look(ref downside, "downside");
            Scribe_Defs.Look(ref aggressive, "aggressive");
            Scribe_Defs.Look(ref rejection, "rejection");
            Scribe_Values.Look(ref duplicated, "duplicated");
            Scribe_Values.Look(ref joinedTick, "joinedTick");
            Scribe_Values.Look(ref downsideTriggersAt, "downsideTriggersAt");
            Scribe_Values.Look(ref canTriggerDownsideAfter, "canTriggerDownsideAfter");
            Scribe_Values.Look(ref triggeredDownside, "triggeredDownside");
            Scribe_Values.Look(ref triggeredAggressive, "triggeredAggressive");
            Scribe_Values.Look(ref triggeredRejection, "triggeredRejection");
            Scribe_Values.Look(ref hasLeft, "hasLeft");
        }
    }
}
