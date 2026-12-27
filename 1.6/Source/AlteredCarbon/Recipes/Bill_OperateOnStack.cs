using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace AlteredCarbon
{
    public class Bill_OperateOnStack : Bill_OperateOnThing
    {
        public Bill_OperateOnStack()
        {

        }
        public Bill_OperateOnStack(Thing thing, RecipeDef recipe, Precept_ThingStyle precept = null)
            : base(thing, recipe, precept)
        {
        }

        // The translation key of the reason why the stack can't be worked on at the moment, or null if it can be.
        // Not checked in ShouldDoNow, since vanilla skips such bills without giving the player any reason.
        public string BlockedReasonKey
        {
            get
            {
                // The needlecast may have started after the bill was added.
                if (targetThing.IsNeedlecasting())
                {
                    return "AC.Needlecasting";
                }
                if (targetThing is Pawn patient)
                {
                    if (patient.ParentHolder is not Building_NeuralConnector connector)
                    {
                        return "AC.NotInNeuralConnector";
                    }
                    if (connector.PowerOn is false)
                    {
                        return "AC.NeuralConnectorHasNoPower";
                    }
                }
                return null;
            }
        }

        public override bool PawnAllowedToStartAnew(Pawn p)
        {
            var reasonKey = BlockedReasonKey;
            if (reasonKey != null)
            {
                JobFailReason.Is(reasonKey.Translate(), Label);
                return false;
            }
            return base.PawnAllowedToStartAnew(p);
        }

        public override string StatusString
        {
            get
            {
                var reasonKey = BlockedReasonKey;
                if (reasonKey != null)
                {
                    return " " + reasonKey.Translate();
                }
                return base.StatusString;
            }
        }

        public override Color BaseColor
        {
            get
            {
                if (BlockedReasonKey != null)
                {
                    // Same as the vanilla color of bills that can't be done now.
                    return new Color(1f, 0.7f, 0.7f, 0.7f);
                }
                return base.BaseColor;
            }
        }

        public override void Notify_PawnDidWork(Pawn p)
        {
            base.Notify_PawnDidWork(p);
            if (targetThing is Pawn patient && patient.ParentHolder is Building_NeuralConnector connector)
            {
                connector.lastBillWorkTicks = Find.TickManager.TicksGame;
            }
        }

        public override string Label => base.Label + " (" + (targetThing.GetNeuralData()?.PawnNameColored ?? "AC.Destroyed".Translate()) + ")";
    }
}

