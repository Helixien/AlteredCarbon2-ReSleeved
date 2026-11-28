using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using PawnSnapshot;

namespace AlteredCarbon
{
    [HotSwappable]
    public class AlteredCarbonManager : GameComponent
    {
        public static AlteredCarbonManager Instance;
        public AlteredCarbonManager()
        {
            Instance = this;
        }
        public AlteredCarbonManager(Game game)
        {
            Instance = this;
        }

        public void ResetStackLimitIfNeeded(ThingDef def)
        {
            if (def.stackLimit != 1)
            {
                def.stackLimit = 1;
                def.drawGUIOverlay = false;
            }
        }

        public void PreInit()
        {
            stacksIndex ??= new Dictionary<int, NeuralStack>();
            pawnsWithStacks ??= new HashSet<Pawn>();
            emptySleeves ??= new HashSet<Pawn>();
            deadPawns ??= new HashSet<Pawn>();
            ResetStackLimitIfNeeded(AC_DefOf.AC_ActiveNeuralStack);
            if (AC_DefOf.AC_ActiveArchotechStack != null)
            {
                ResetStackLimitIfNeeded(AC_DefOf.AC_ActiveArchotechStack);
            }
        }
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            PreInit();
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            PreInit();
        }
        public void TryAddRelationships(Pawn pawn, StackGroupData stackData)
        {
            stackData.AssignRelationships(pawn);
            if (pawn.IsCopy() && pawn.CanThink())
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(AC_DefOf.AC_JustCopy);
                Pawn otherPawn = pawn.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.Spouse);
                if (pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Spouse, otherPawn))
                {
                    pawn.needs.mood.thoughts.memories.TryGainMemory(AC_DefOf.AC_LostMySpouse, otherPawn);
                }

                otherPawn = pawn.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.Fiance);
                if (pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Fiance, otherPawn))
                {
                    pawn.needs.mood.thoughts.memories.TryGainMemory(AC_DefOf.AC_LostMyFiance, otherPawn);
                }

                otherPawn = pawn.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.Lover);
                if (pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Lover, otherPawn))
                {
                    pawn.needs.mood.thoughts.memories.TryGainMemory(AC_DefOf.AC_LostMyLover, otherPawn);
                }
            }
        }

        public void ReplacePawnWithStack(Pawn pawn, NeuralStack stack)
        {
            var stackData = stack.NeuralData.StackGroupData;
            if (stackData.originalPawn == pawn)
            {
                stackData.originalPawn = null;
                stackData.originalStack = stack;
            }
            else if (stackData.copiedPawns.Contains(pawn))
            {
                stackData.copiedPawns.Remove(pawn);
                stackData.copiedStacks.Add(stack);
            }
        }

        public void ReplaceStackWithPawn(NeuralStack stack, Pawn pawn)
        {
            var stackData = stack.NeuralData.StackGroupData;
            if (stackData.originalStack == stack)
            {
                stackData.originalStack = null;
                stackData.originalPawn = pawn;
            }
            else if (stackData.copiedStacks.Contains(stack))
            {
                stackData.copiedStacks.Remove(stack);
                stackData.copiedPawns.Add(pawn);
            }
        }

        public void RegisterStack(NeuralStack stack)
        {
            var stackData = stack.NeuralData.StackGroupData;
            if (stack.NeuralData.isCopied)
            {
                stackData.copiedStacks.Add(stack);
            }
            else
            {
                stackData.originalStack = stack;
            }
            stack.NeuralData.hostPawn = null;
        }

        public void RegisterPawn(Pawn pawn)
        {
            if (pawn.HasNeuralStack(out Hediff_NeuralStack hediff))
            {
                var stackData = hediff.NeuralData.StackGroupData;
                if (hediff.NeuralData.isCopied)
                {
                    stackData.copiedPawns.Add(pawn);
                }
                else
                {
                    stackData.originalPawn = pawn;
                }
                emptySleeves.Remove(pawn);
                pawnsWithStacks.Add(pawn);
            }
        }

        public void RegisterExtractedStack(Pawn pawn, NeuralStack stack)
        {
            pawnsWithStacks.Remove(pawn);
            StacksIndex[pawn.thingIDNumber] = stack;
        }

		public bool suppressBodyChangeRegistration;

		public void RegisterBodyChange(Pawn oldBody, Pawn newBody)
		{
			if (suppressBodyChangeRegistration)
			{
				return;
			}
			replacedBodies.Remove(newBody);
			if (oldBody is not null && oldBody != newBody && (oldBody.Dead || oldBody.IsEmptySleeve()))
			{
				replacedBodies[oldBody] = newBody;
			}
		}

		public Pawn GetCurrentBody(Pawn pawn)
		{
			var current = pawn;
			while (current is not null && replacedBodies.TryGetValue(current, out var next))
			{
				current = next;
			}
			return current;
		}

        public int GetStackGroupID(NeuralStack neuralStack)
        {
            if (neuralStack.NeuralData.stackGroupID != 0)
            {
                return neuralStack.NeuralData.stackGroupID;
            }
            return stacksRelationships.Count + 1;
        }

        public List<(int frame, Action action)> actionsToDo = new();
        public override void GameComponentUpdate()
        {
            base.GameComponentUpdate();
            for (int i = actionsToDo.Count - 1; i >= 0; i--)
            {
                if (Time.frameCount >= actionsToDo[i].frame)
                {
                    actionsToDo[i].action();
                    actionsToDo.RemoveAt(i);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            pawnsWithStacks.RemoveWhere(x => x is null || x.Destroyed);
            Scribe_Collections.Look(ref stacksIndex, "stacksIndex", LookMode.Value, LookMode.Reference, ref pawnKeys, ref stacksValues);
            Scribe_Collections.Look(ref pawnsWithStacks, "pawnsWithStacks", LookMode.Reference);
            Scribe_Collections.Look(ref emptySleeves, "emptySleeves", LookMode.Reference);
            Scribe_Collections.Look(ref deadPawns, "deadPawns", LookMode.Reference);
            Scribe_Collections.Look(ref stacksRelationships, "stacksRelationships", LookMode.Value, LookMode.Deep, ref stacksRelationshipsKeys, ref stacksRelationshipsValues);
			if (Scribe.mode == LoadSaveMode.Saving)
			{
				foreach (var entry in replacedBodies.ToList())
				{
					if (entry.Value.Discarded)
					{
						var successor = GetCurrentBody(entry.Value);
						if (successor != entry.Value && successor.Discarded is false)
						{
							replacedBodies[entry.Key] = successor;
						}
					}
				}
				replacedBodies.RemoveAll(x => x.Key.Discarded || x.Value.Discarded);
			}
			Scribe_Collections.Look(ref replacedBodies, "replacedBodies", LookMode.Reference, LookMode.Reference, ref replacedBodiesKeys, ref replacedBodiesValues, logNullErrors: false, saveDestroyedKeys: true, saveDestroyedValues: true);
			if (Scribe.mode == LoadSaveMode.PostLoadInit)
			{
				replacedBodies ??= new Dictionary<Pawn, Pawn>();
				replacedBodies.RemoveAll(x => x.Value is null);
			}
            pawnsWithStacks.RemoveWhere(x => x is null || x.Destroyed);
            Instance = this;
        }

        public Dictionary<int, StackGroupData> stacksRelationships = new Dictionary<int, StackGroupData>();
        private List<int> stacksRelationshipsKeys = new List<int>();
        private List<StackGroupData> stacksRelationshipsValues = new List<StackGroupData>();

		public Dictionary<Pawn, Pawn> replacedBodies = [];
		private List<Pawn> replacedBodiesKeys = [];
		private List<Pawn> replacedBodiesValues = [];

        private HashSet<Pawn> pawnsWithStacks = new HashSet<Pawn>();
        public HashSet<Pawn> PawnsWithStacks
        {
            get
            {
                if (pawnsWithStacks is null)
                {
                    pawnsWithStacks = new HashSet<Pawn>();
                }
                return pawnsWithStacks.Where(x => x != null).ToHashSet();
            }
        }

        public HashSet<Pawn> emptySleeves = new HashSet<Pawn>();
        public HashSet<Pawn> deadPawns = new HashSet<Pawn>();

        private Dictionary<int, NeuralStack> stacksIndex;
        public Dictionary<int, NeuralStack> StacksIndex
        {
            get
            {
                if (stacksIndex is null)
                {
                    stacksIndex = new Dictionary<int, NeuralStack>();
                }
                return stacksIndex;
            }
        }
        private List<int> pawnKeys = new List<int>();
        private List<NeuralStack> stacksValues = new List<NeuralStack>();
    }
}
