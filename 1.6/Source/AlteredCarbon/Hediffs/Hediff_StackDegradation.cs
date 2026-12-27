using RimWorld;
using Verse;

namespace AlteredCarbon
{

    public class Hediff_StackDegradation : HediffWithComps
    {
        public float stackDegradation;
        public override string Label => base.Label + " (" + stackDegradation.ToStringPercent() + ")";
        public override bool ShouldRemove => stackDegradation <= 0;
        public override void Tick()
        {
            base.Tick();
            stackDegradation -= 0.01f / GenDate.TicksPerDay;
        }
        // The stack only takes its value from this hediff, so it would otherwise keep the last one after recovering.
        // Not done in NeuralData.CopyFromPawn, since a missing hediff doesn't always mean that the stack recovered:
        // needlecast sleeves and dummy pawns never have it.
        public override void PostRemoved()
        {
            base.PostRemoved();
            if (pawn.HasNeuralStack(out var stack))
            {
                stack.NeuralData.stackDegradation = 0f;
            }
        }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stackDegradation, "hediff");
        }
    }
}