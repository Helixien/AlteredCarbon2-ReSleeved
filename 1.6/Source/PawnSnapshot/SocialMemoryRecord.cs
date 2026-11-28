using RimWorld;
using Verse;

namespace PawnSnapshot
{
	public class SocialMemoryRecord : IExposable
	{
		public Pawn holder;
		public Thought_Memory memory;

		public void ExposeData()
		{
			Scribe_References.Look(ref holder, "holder", saveDestroyedThings: true);
			Scribe_Deep.Look(ref memory, "memory");
		}
	}
}
