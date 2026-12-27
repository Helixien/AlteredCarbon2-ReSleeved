using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace AlteredCarbon
{
    [HotSwappable]
    public class Recipe_EditActiveNeuralStack : Recipe_OperateOnNeuralStack
    {
        public override void Notify_IterationCompleted(Pawn billDoer, List<Thing> ingredients)
        {
            base.Notify_IterationCompleted(billDoer, ingredients);
            var origData = NeuralData(billDoer);
            var rewrittenData = origData.neuralDataRewritten;
            var faction = origData.Faction;
            if (faction != null && faction != Faction.OfPlayer)
            {
                Faction.OfPlayer.TryAffectGoodwillWith(faction, faction.GoodwillToMakeHostile(Faction.OfPlayer), canSendMessage: true, !faction.temporary, AC_DefOf.AC_EditedStack);
            }

            int intellectualSkill = billDoer.skills.GetSkill(SkillDefOf.Intellectual).Level;
            float degradationOffset = GetDegradationOffset(intellectualSkill);
            origData.stackDegradationToAdd *= (1 - degradationOffset);
            rewrittenData.stackDegradation += origData.stackDegradationToAdd;
            rewrittenData.stackDegradation = Mathf.Clamp01(rewrittenData.stackDegradation);
            rewrittenData.neuralDataRewritten = null;
            rewrittenData.trackedToMatrix = origData.trackedToMatrix;

            var thing = Thing(billDoer);
            if (thing is NeuralStack stack)
            {
                stack.NeuralData = rewrittenData;
                if (stack.Spawned)
                {
                    stack.Map.mapDrawer.MapMeshDirty(stack.Position, MapMeshFlagDefOf.Things);
                }
            }
            else if (thing is Pawn pawn && pawn.HasNeuralStack(out var hediff))
            {
                var stackDegradation = rewrittenData.stackDegradation;
                rewrittenData.OverwritePawn(pawn);
                hediff.NeuralData = rewrittenData;
                // Setting the data copies it from the pawn again, including the degradation from before the edit.
                rewrittenData.stackDegradation = stackDegradation;
                Recipe_InstallActiveNeuralStack.ApplyStackDegradation(pawn, hediff);
            }
        }

        // 5% less degradation for each level above 12, the lowest the recipe allows. Capped at the value for level 20
        // in case mods (Endless Growth) raise the maximum skill level.
        private float GetDegradationOffset(int intellectualSkill)
        {
            return Mathf.Clamp((intellectualSkill - 12) * 0.05f, 0f, 0.4f);
        }
    }
}

