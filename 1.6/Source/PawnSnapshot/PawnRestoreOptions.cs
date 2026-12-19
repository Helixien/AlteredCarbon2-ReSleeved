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
        public bool IsDummyRestoration;
        // Grants a restored creep joiner its benefit's and downside's abilities, which a new body doesn't have yet.
        public bool RestoreCreepJoinerAbilities = true;
        // Disables a restored creep joiner's downside, aggressive and rejection responses, like for a vanilla duplicate.
        public bool MarkCreepJoinerDuplicated;
        // Lets mod compatibility entries change state outside the restored pawn, such as taking a unique
        // designation from other pawns. Off for restorations that mustn't affect other pawns, like a dummy pawn
        // or a body kept in sync with a mind that is currently in another body.
        public bool ChangeGlobalState = true;

		public Pawn ReplacedPawn;
        public List<string> IgnoredTraitDefNames;
        public Func<Def, bool> RetainExtraAbility;
        public Func<Def, bool> RetainLearnedAbility;
    }
}
