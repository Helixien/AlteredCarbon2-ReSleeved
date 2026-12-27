using Verse;
using RimWorld;
using Verse.AI;

namespace AlteredCarbon
{
    public class WorkGiver_CarryToNeuralConnector : WorkGiver_CarryToBuilding
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(AC_DefOf.AC_NeuralConnector);

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            return !ModsConfig.BiotechActive;
        }

        // Vanilla also carries pawns who are incapable of this work type, even if they can walk.
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return t is Building_NeuralConnector { SelectedPawn: { } patient } && Building_NeuralConnector.MustBeCarried(patient)
                && base.HasJobOnThing(pawn, t, forced);
        }

        public override string PostProcessedGerund(Job job)
        {
            return "AC.CarryingPawnTo".Translate(job.targetB.Pawn.Named("PAWN"));
        }
    }
}
