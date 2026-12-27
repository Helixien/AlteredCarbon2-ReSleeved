using System;
using System.Collections.Generic;
using Verse;

namespace PawnSnapshot
{
    public class PawnRestoreOptions
    {
        public bool RestoreBody;
        public bool RestoreRelations = true;

		public bool RestoreSocialMemories = true;
        public bool RestoreFactionLeadership = true;
        public bool RestorePsycasts = true;
        public bool RestoreRoyalty = true;
        public bool RestoreIdeology = true;
        // Gives the pawn back its ideoligion role. Only used when RestoreIdeology is on.
        public bool RestoreIdeoRoles = true;
        // Gives the pawn back the inspiration it had. Turn it off when the snapshot's pawn keeps its own inspiration, like
        // when making a clone, or each restored pawn would get another copy of it.
        public bool RestoreInspiration = true;
        // Makes the pawn as guilty as it was, replacing the body's own guilt. Turn it off when making a clone of a living
        // pawn, since the original is the guilty one.
        public bool RestoreGuilt = true;
        // Gives the pawn and its partners back their pregnancy approaches, including the choices of mods where pawns choose
        // them. Vanilla's and VEF's approaches are restored with the relations, so they also need RestoreRelations. Turn it
        // off along with the relations when making a clone of a living pawn, or it would only get the choices.
        public bool RestorePregnancyApproaches = true;
        // Only used when RestoreBody is on.
        public bool RestoreTattoos = true;
        public bool IsDummyRestoration;
        // Grants a restored creep joiner its benefit's and downside's abilities, which a new body doesn't have yet.
        public bool RestoreCreepJoinerAbilities = true;
        // Disables a restored creep joiner's downside, aggressive and rejection responses, like for a vanilla duplicate.
        public bool MarkCreepJoinerDuplicated;
        // Lets mod compatibility entries change state outside the restored pawn, such as taking a unique
        // designation from other pawns. Off for restorations that mustn't affect other pawns, like a dummy pawn
        // or a body kept in sync with a mind that is currently in another body.
        public bool ChangeGlobalState = true;

        // Returns the body that a stored pawn's mind is in now. Set by the snapshot, for its mod compatibility entries.
        public Func<Pawn, Pawn> ResolveCurrentPawn { get; internal set; } = static pawn => pawn;

		public Pawn ReplacedPawn;
        public List<string> IgnoredTraitDefNames;
        public Func<Def, bool> RetainExtraAbility;
        public Func<Def, bool> RetainLearnedAbility;
    }
}
