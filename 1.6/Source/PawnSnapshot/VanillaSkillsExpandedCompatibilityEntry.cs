using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
    public class VanillaSkillsExpandedCompatibilityEntry : ModCompatibilityEntry
    {
        private List<IExposable> expertiseRecords;
        public VanillaSkillsExpandedCompatibilityEntry() { }

        public VanillaSkillsExpandedCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public override void FetchData(Pawn pawn)
        {
            expertiseRecords = GetExpertises(pawn);
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (expertiseRecords != null)
            {
                SetExpertises(pawn, expertiseRecords);
            }
        }

        public List<IExposable> GetExpertises(Pawn pawn)
        {
            VSE.ExpertiseTracker expertiseTracker = VSE.ExpertiseTrackers.Expertise(pawn);
            if (expertiseTracker != null)
            {
                return CopyExpertises(expertiseTracker.AllExpertise.Cast<IExposable>().ToList(), null);
            }
            return null;
        }

        // Copies the records, so the snapshot and every pawn restored from it each have their own.
        private static List<IExposable> CopyExpertises(List<IExposable> expertises, Pawn pawn)
        {
            if (expertises == null)
            {
                return null;
            }
            // A loop rather than Select, since a lambda would have VSE's type as its parameter, and VSE is optional.
            var copies = new List<IExposable>();
            foreach (var expertise in expertises.Cast<VSE.ExpertiseRecord>())
            {
                copies.Add(new VSE.ExpertiseRecord(pawn, expertise.def)
                {
                    Level = expertise.Level,
                    XpSinceLastLevel = expertise.XpSinceLastLevel,
                    // The constructor sets the threshold for level 0, and the Level setter doesn't update it.
                    XpRequiredForLevelUp = SkillRecord.XpRequiredToLevelUpFrom(expertise.Level)
                });
            }
            return copies;
        }

        public void SetExpertises(Pawn pawn, List<IExposable> expertises)
        {
            VSE.ExpertiseTracker expertiseTracker = VSE.ExpertiseTrackers.Expertise(pawn);
            if (expertiseTracker != null)
            {
                expertiseTracker.ClearExpertise();
                if (expertises != null)
                {
                    foreach (var expertise in CopyExpertises(expertises, pawn).Cast<VSE.ExpertiseRecord>())
                    {
                        expertiseTracker.AllExpertise.Add(expertise);
                    }
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref expertiseRecords, "expertiseRecords", LookMode.Deep);
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            expertiseRecords = CopyExpertises((other as VanillaSkillsExpandedCompatibilityEntry).expertiseRecords, null);
        }
    }
}
