using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace PawnSnapshot
{
    public class AspirationsCompatibilityEntry : ModCompatibilityEntry
    {
        // Stored in place of an aspiration that no longer exists, so that it's replaced like any other missing one.
        // The brackets aren't allowed in a defName, so it can't match an actual aspiration.
        private const string MissingAspiration = "[MissingAspiration]";

        // Null or empty when no pawn with the fulfillment need was captured. Restoring then keeps the body's own.
        private List<string> aspirations = new List<string>();
        private List<int> aspirationsCompletedTicks = new List<int>();
        public AspirationsCompatibilityEntry() { }
        public AspirationsCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            // Only adults have the need. A mind that was put into a child's body keeps the aspirations stored before.
            if (pawn?.needs?.TryGetNeed<VAspirE.Need_Fulfillment>() == null)
            {
                return;
            }
            aspirations = GetAspirations(pawn);
            aspirationsCompletedTicks = GetCompletedAspirations(pawn);
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            var need = pawn?.needs?.TryGetNeed<VAspirE.Need_Fulfillment>();
            if (need == null || aspirations.NullOrEmpty())
            {
                return;
            }
            RestoreAspirations(pawn);
            // Completing an aspiration is the only thing that raises the level, by exactly 1, so it always matches
            // the number of completed aspirations. The body would otherwise keep its previous mind's level.
            need.CurLevel = need.NumCompleted;
            // Rolled as 4 or 5 along with the aspirations, and only used for the height of their icons. Clamped, since
            // the list can be shorter (not enough valid aspirations) or longer (added in dev mode).
            need.aspirationsForThisPawn = Mathf.Clamp(need.Aspirations.Count, 4, 5);
        }

        // Each aspiration is restored with its completion tick, so the two lists stay aligned when an aspiration's def
        // no longer exists (e.g. it came from a mod that was removed).
        private void RestoreAspirations(Pawn pawn)
        {
            var need = pawn.needs.TryGetNeed<VAspirE.Need_Fulfillment>();
            need.Aspirations.Clear();
            need.completedTicks.Clear();
            var missing = 0;
            for (var i = 0; i < aspirations.Count; i++)
            {
                var def = DefDatabase<VAspirE.AspirationDef>.GetNamedSilentFail(aspirations[i]);
                if (def == null)
                {
                    missing++;
                    continue;
                }
                need.Aspirations.Add(def);
                // Snapshots without completion ticks restore the aspirations as not completed.
                need.completedTicks.Add(i < aspirationsCompletedTicks?.Count ? aspirationsCompletedTicks[i] : -1);
            }
            if (missing > 0)
            {
                AddReplacementAspirations(pawn, missing);
            }
        }

        // Picks aspirations by the same rules as Vanilla Aspirations Expanded. Without replacements, the pawn could end
        // up with less than the 4 aspirations it needs to complete for its final growth moment.
        private static void AddReplacementAspirations(Pawn pawn, int count)
        {
            var need = pawn.needs.TryGetNeed<VAspirE.Need_Fulfillment>();
            var states = VAspirE.VanillaAspirationsExpanded_Mod.settings.aspirationStates;
            var candidates = new List<VAspirE.AspirationDef>();
            foreach (var def in DefDatabase<VAspirE.AspirationDef>.AllDefsListForReading)
            {
                if (states.TryGetValue(def.defName, out var enabled) && enabled
                    && !need.Aspirations.Contains(def) && def.Worker.ValidOn(pawn))
                {
                    candidates.Add(def);
                }
            }
            // Seeded like the mod's own roll, so restoring the same data onto the same pawn gives the same replacements.
            using (new RandBlock(pawn.thingIDNumber))
            {
                for (var i = 0; i < count && candidates.TryRandomElement(out var def); i++)
                {
                    candidates.Remove(def);
                    need.Aspirations.Add(def);
                    need.completedTicks.Add(-1);
                }
            }
        }

        private List<string> GetAspirations(Pawn pawn)
        {
            var need = pawn?.needs?.TryGetNeed<VAspirE.Need_Fulfillment>();
            if (need != null)
            {
                var list = new List<string>();
                foreach (var asp in need.Aspirations)
                {
                    list.Add(asp?.defName ?? MissingAspiration);
                }
                return list;
            }
            return null;
        }

        private List<int> GetCompletedAspirations(Pawn pawn)
        {
            var need = pawn?.needs?.TryGetNeed<VAspirE.Need_Fulfillment>();
            if (need != null)
            {
                return need.completedTicks.ToList();
            }
            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref aspirations, "aspirations", LookMode.Value);
            Scribe_Collections.Look(ref aspirationsCompletedTicks, nameof(aspirationsCompletedTicks), LookMode.Value);
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var otherData = (other as AspirationsCompatibilityEntry);
            aspirations = otherData.aspirations.CopyList();
            aspirationsCompletedTicks = otherData.aspirationsCompletedTicks.CopyList();
        }
    }
}
