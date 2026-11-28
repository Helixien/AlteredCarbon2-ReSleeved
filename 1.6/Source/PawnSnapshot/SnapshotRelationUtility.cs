using System.Linq;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
	public static class SnapshotRelationUtility
	{
		public static bool TryAddDirectRelation(Pawn from, PawnRelationDef def, Pawn to, int startTicks)
		{
			if (from == to || from.relations.DirectRelationExists(def, to))
			{
				return false;
			}
			def.Worker.OnRelationCreated(from, to);
			from.relations.directRelations.Add(new DirectPawnRelation(def, to, startTicks));
			from.relations.GainedOrLostDirectRelation();
			if (to.relations is not null)
			{
				to.relations.pawnsWithDirectRelationsWithMe.Add(from);
				if (def.reflexive && to.relations.DirectRelationExists(def, from) is false)
				{
					to.relations.directRelations.Add(new DirectPawnRelation(def, from, startTicks));
					from.relations.pawnsWithDirectRelationsWithMe.Add(to);
				}
				to.relations.GainedOrLostDirectRelation();
			}
			if (Current.ProgramState == ProgramState.Playing)
			{
				if (from.Dead is false)
				{
					for (var i = from.health.hediffSet.hediffs.Count - 1; i >= 0; i--)
					{
						from.health.hediffSet.hediffs[i].Notify_RelationAdded(to, def);
					}
				}
				if (to.Dead is false)
				{
					for (var i = to.health.hediffSet.hediffs.Count - 1; i >= 0; i--)
					{
						to.health.hediffSet.hediffs[i].Notify_RelationAdded(from, def);
					}
				}
			}
			return true;
		}

		public static bool TryRemoveDirectRelation(Pawn from, PawnRelationDef def, Pawn to)
		{
			if (def.implied)
			{
				Log.Warning($"Tried to remove implied pawn relation {def}, pawn={from}, otherPawn={to}");
				return false;
			}
			for (var i = 0; i < from.relations.directRelations.Count; i++)
			{
				var relation = from.relations.directRelations[i];
				if (relation.def != def || relation.otherPawn != to)
				{
					continue;
				}
				if (def.reflexive && to.relations is not null)
				{
					var mirror = to.relations.directRelations.Find(x => x.def == def && x.otherPawn == from);
					if (mirror is not null)
					{
						mirror.def.Worker.OnRelationRemoved(to, from);
						to.relations.directRelations.Remove(mirror);
						if (to.relations.directRelations.Any(x => x.otherPawn == from) is false)
						{
							from.relations.pawnsWithDirectRelationsWithMe.Remove(to);
						}
					}
				}
				relation.def.Worker.OnRelationRemoved(from, to);
				from.relations.directRelations.RemoveAt(i);
				if (from.relations.directRelations.Any(x => x.otherPawn == to) is false)
				{
					to.relations?.pawnsWithDirectRelationsWithMe.Remove(from);
				}
				from.relations.GainedOrLostDirectRelation();
				to.relations?.GainedOrLostDirectRelation();
				return true;
			}
			return false;
		}

		public static void RetargetDirectRelation(Pawn holder, DirectPawnRelation relation, Pawn newOther)
		{
			var oldOther = relation.otherPawn;
			if (oldOther == newOther)
			{
				return;
			}
			if (newOther == holder || holder.relations.DirectRelationExists(relation.def, newOther))
			{
				holder.relations.directRelations.Remove(relation);
			}
			else
			{
				relation.otherPawn = newOther;
				newOther.relations.pawnsWithDirectRelationsWithMe.Add(holder);
				newOther.relations.GainedOrLostDirectRelation();
			}
			if (oldOther?.relations is not null)
			{
				UnregisterIfNoLongerRelated(holder, oldOther);
				oldOther.relations.GainedOrLostDirectRelation();
			}
			holder.relations.GainedOrLostDirectRelation();
		}

		public static void MoveDirectRelation(Pawn from, DirectPawnRelation relation, Pawn to)
		{
			from.relations.directRelations.Remove(relation);
			var other = relation.otherPawn;
			var add = other != to && to.relations.DirectRelationExists(relation.def, other) is false;
			if (add)
			{
				to.relations.directRelations.Add(relation);
			}
			if (other?.relations is not null)
			{
				UnregisterIfNoLongerRelated(from, other);
				if (add)
				{
					other.relations.pawnsWithDirectRelationsWithMe.Add(to);
				}
				other.relations.GainedOrLostDirectRelation();
			}
			from.relations.GainedOrLostDirectRelation();
			to.relations.GainedOrLostDirectRelation();
		}

		private static void UnregisterIfNoLongerRelated(Pawn from, Pawn to)
		{
			if (from.relations.directRelations.Any(x => x.otherPawn == to) is false)
			{
				to.relations.pawnsWithDirectRelationsWithMe.Remove(from);
			}
		}
	}
}
