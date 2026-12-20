using RimWorld;
using System.Collections.Generic;
using Verse;

namespace PawnSnapshot
{
    // Snapshot of a child's learning: the learning desires, the learning need and the growth points.
    public class LearningData : IExposable
    {
        // Null when the pawn had no learning tracker, which only children have.
        public List<LearningDesireDef> activeDesires;
        public int newLearningDesireTicksLeft;
        // Negative when the pawn had no learning need, or its growth points were never set (as for pawns generated
        // as adults). Restoring then keeps the body's own.
        public float learningLevel = -1f;
        public float growthPoints = -1f;

        public static LearningData CaptureFrom(Pawn pawn)
        {
            var data = new LearningData();
            if (pawn.learning != null)
            {
                data.activeDesires = pawn.learning.active.CopyList();
                data.newLearningDesireTicksLeft = pawn.learning.newLearningDesireTicksLeft;
            }
            if (pawn.needs?.learning != null)
            {
                data.learningLevel = pawn.needs.learning.CurLevel;
            }
            if (pawn.ageTracker != null)
            {
                // Growth points can't be gained while a growth moment letter is waiting for a choice. The letter has
                // already used the current points, and resets them on the pawn it was sent for once it's resolved.
                data.growthPoints = pawn.ageTracker.canGainGrowthPoints ? pawn.ageTracker.growthPoints : 0f;
            }
            return data;
        }

        public void RestoreTo(Pawn pawn)
        {
            if (activeDesires != null && pawn.learning != null)
            {
                pawn.learning.active = activeDesires.CopyList();
                pawn.learning.newLearningDesireTicksLeft = newLearningDesireTicksLeft;
            }
            if (learningLevel >= 0f && pawn.needs != null)
            {
                // The body may not have the need yet, for example if it was an empty sleeve until now.
                pawn.needs.AddOrRemoveNeedsAsAppropriate();
                if (pawn.needs.learning != null)
                {
                    pawn.needs.learning.CurLevel = learningLevel;
                }
            }
            // Restored onto adults as well. They don't use growth points, but keep them for when the mind is captured
            // again and moved back into a child's body.
            if (growthPoints >= 0f)
            {
                pawn.ageTracker.growthPoints = growthPoints;
            }
        }

        public LearningData Copy()
        {
            var copy = (LearningData)MemberwiseClone();
            copy.activeDesires = activeDesires?.CopyList();
            return copy;
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref activeDesires, "activeDesires", LookMode.Def);
            Scribe_Values.Look(ref newLearningDesireTicksLeft, "newLearningDesireTicksLeft");
            Scribe_Values.Look(ref learningLevel, "learningLevel", -1f);
            Scribe_Values.Look(ref growthPoints, "growthPoints", -1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                activeDesires.CleanupList();
            }
        }
    }
}
