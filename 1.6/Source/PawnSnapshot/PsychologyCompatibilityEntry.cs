using System.Collections.Generic;
using Verse;

namespace PawnSnapshot
{
    public class PsychologyCompatibilityEntry : ModCompatibilityEntry
    {
        public const string OriginalId = "Community.Psychology.UnofficialUpdate";
        public const string ResurrectedId = "tk421storm.PsychologyResurrected";

        private PsychologyData psychologyData;
        public PsychologyCompatibilityEntry() { }

        public PsychologyCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            psychologyData = GetPsychologyData(pawn);
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (psychologyData != null)
            {
                SetPsychologyData(pawn, psychologyData, options);
            }
        }


        private PsychologyData GetPsychologyData(Pawn pawn)
        {
            Psychology.CompPsychology comp = ThingCompUtility.TryGetComp<Psychology.CompPsychology>(pawn);
            if (comp != null)
            {
                PsychologyData psychologyData = new PsychologyData();
                Psychology.Pawn_SexualityTracker sexualityTracker = comp.Sexuality;
                psychologyData.sexDrive = sexualityTracker.sexDrive;
                psychologyData.romanticDrive = sexualityTracker.romanticDrive;
                psychologyData.kinseyRating = sexualityTracker.kinseyRating;
                psychologyData.knownSexualities = sexualityTracker.knownSexualities;

                var psyche = comp.Psyche;
                psychologyData.nodeRatings = new Dictionary<string, float>();
                foreach (var node in psyche.PersonalityNodes)
                {
                    psychologyData.nodeRatings[node.def.defName] = node.rawRating;
                }
                psychologyData.upbringing = psyche.upbringing;
                psychologyData.lastDateTick = psyche.lastDateTick;
                psychologyData.lastSeenLoverTick = comp.LDRTick;
                if (modIdentifier == ResurrectedId)
                {
                    PsychologyResurrected.Fetch(pawn, psychologyData);
                }
                // Copied, so the snapshot doesn't share the live pawn's dictionary.
                return psychologyData.Copy();
            }
            return null;
        }

        private void SetPsychologyData(Pawn pawn, PsychologyData psychologyData, PawnRestoreOptions options)
        {
            Psychology.CompPsychology comp = ThingCompUtility.TryGetComp<Psychology.CompPsychology>(pawn);
            if (comp != null)
            {
                // Copied, so the pawn doesn't share the snapshot's dictionaries.
                psychologyData = psychologyData.Copy();
                psychologyData.ResolvePawns(pawn, options.ResolveCurrentPawn);
                if (modIdentifier == ResurrectedId && options.ChangeGlobalState)
                {
                    // Before the tracker is replaced, since it has the partners of the mind that was in this body.
                    PsychologyResurrected.RemovePartnersChoices(pawn);
                }
                Psychology.Pawn_SexualityTracker sexualityTracker = new Psychology.Pawn_SexualityTracker(pawn)
                {
                    sexDrive = psychologyData.sexDrive,
                    romanticDrive = psychologyData.romanticDrive,
                    kinseyRating = psychologyData.kinseyRating
                };
                sexualityTracker.knownSexualities = psychologyData.knownSexualities;
                comp.Sexuality = sexualityTracker;
                if (psychologyData.nodeRatings != null)
                {
                    SetPersonality(pawn, comp, psychologyData);
                }
                if (modIdentifier == ResurrectedId)
                {
                    PsychologyResurrected.Set(pawn, psychologyData, options);
                }
            }
        }

        private void SetPersonality(Pawn pawn, Psychology.CompPsychology comp, PsychologyData psychologyData)
        {
            // A new tracker is used, since the old one caches opinions and disagreements of the previous mind.
            var psyche = new Psychology.Pawn_PsycheTracker(pawn);
            // Gives every node a rating based on the pawn's ID, which nodes missing from the snapshot keep.
            psyche.Initialize();
            foreach (var node in psyche.PersonalityNodes)
            {
                if (psychologyData.nodeRatings.TryGetValue(node.def.defName, out var rating))
                {
                    node.rawRating = rating;
                }
            }
            psyche.upbringing = psychologyData.upbringing;
            psyche.lastDateTick = psychologyData.lastDateTick;
            comp.Psyche = psyche;
            comp.LDRTick = psychologyData.lastSeenLoverTick;
        }

        public override void RemoveStaleReferences()
        {
            psychologyData?.knownSexualities?.RemoveAll(kvp => kvp.Key.Discarded);
            psychologyData?.pregnancyApproachChoices?.RemoveAll(static kvp => kvp.Key.Discarded);
            psychologyData?.relevance?.RemoveAll(static kvp => kvp.Key.Discarded);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.LoadingVars && !isActive)
            {
                UseActiveVersion();
            }
            Scribe_Deep.Look(ref psychologyData, "psychologyData");
        }

        // Both versions store the same data, so data saved with one of them is kept when switching to the other.
        private void UseActiveVersion()
        {
            foreach (var identifier in new[] { OriginalId, ResurrectedId })
            {
                if (ModLister.AnyModActiveNoSuffix([identifier]))
                {
                    modIdentifier = identifier;
                    isActive = true;
                    return;
                }
            }
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            psychologyData = (other as PsychologyCompatibilityEntry).psychologyData?.Copy();
        }
    }
}
