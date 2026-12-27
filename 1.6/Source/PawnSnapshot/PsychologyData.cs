using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PawnSnapshot
{
    public class PsychologyData : IExposable
    {
        public int kinseyRating;
        public float sexDrive;
        public float romanticDrive;
        public Dictionary<Pawn, int> knownSexualities;
        // The personality, by the names of its nodes. Null in snapshots taken before it was stored.
        public Dictionary<string, float> nodeRatings;
        public int upbringing;
        public int lastDateTick;
        // The last time the pawn was on the same map as its partner, used for the long distance relationship thought.
        public int lastSeenLoverTick;
        // The rest only exists in Psychology Resurrected. A negative drive or null means that it wasn't stored.
        public float familyDrive = -1f;
        // The approaches the pawns chose themselves. One that differs from the current approach was changed by the player.
        public Dictionary<Pawn, PregnancyApproach> pregnancyApproachChoices;
        // The last date with each partner, by the partner's ID.
        public Dictionary<int, int> lastDateTickWith;
        // How much other pawns matter to this one.
        public Dictionary<Pawn, float> relevance;
        public PsychologyData()
        {

        }

        // Gives the copy its own dictionaries, so changes on one pawn don't leak into another.
        public PsychologyData Copy()
        {
            var copy = (PsychologyData)MemberwiseClone();
            if (knownSexualities != null)
            {
                copy.knownSexualities = new Dictionary<Pawn, int>(knownSexualities);
            }
            if (nodeRatings != null)
            {
                copy.nodeRatings = new Dictionary<string, float>(nodeRatings);
            }
            if (pregnancyApproachChoices != null)
            {
                copy.pregnancyApproachChoices = new Dictionary<Pawn, PregnancyApproach>(pregnancyApproachChoices);
            }
            if (lastDateTickWith != null)
            {
                copy.lastDateTickWith = new Dictionary<int, int>(lastDateTickWith);
            }
            if (relevance != null)
            {
                copy.relevance = new Dictionary<Pawn, float>(relevance);
            }
            copy.knownSexualitiesWorkingKeys = null;
            copy.knownSexualitiesWorkingValues = null;
            copy.pregnancyApproachChoicesWorkingKeys = null;
            copy.pregnancyApproachChoicesWorkingValues = null;
            copy.relevanceWorkingKeys = null;
            copy.relevanceWorkingValues = null;
            return copy;
        }

        // Replaces the stored pawns with the bodies their minds are in now. Only call it on a copy that's being restored.
        public void ResolvePawns(Pawn owner, Func<Pawn, Pawn> resolveCurrentPawn)
        {
            knownSexualities = ResolveKeys(knownSexualities, owner, resolveCurrentPawn);
            pregnancyApproachChoices = ResolveKeys(pregnancyApproachChoices, owner, resolveCurrentPawn);
            relevance = ResolveKeys(relevance, owner, resolveCurrentPawn);
        }

        private static Dictionary<Pawn, T> ResolveKeys<T>(Dictionary<Pawn, T> dict, Pawn owner, Func<Pawn, Pawn> resolveCurrentPawn)
        {
            if (dict is null)
            {
                return null;
            }
            var resolved = new Dictionary<Pawn, T>();
            foreach (var pair in dict)
            {
                var current = resolveCurrentPawn(pair.Key);
                if (current is null || current == owner)
                {
                    continue;
                }
                // The value stored for the current body is newer than the one for a previous body of the same mind.
                if (current == pair.Key || !resolved.ContainsKey(current))
                {
                    resolved[current] = pair.Value;
                }
            }
            return resolved;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref this.kinseyRating, "kinseyRating", 0, false);
            Scribe_Values.Look(ref this.sexDrive, "sexDrive", 1f, false);
            Scribe_Values.Look(ref this.romanticDrive, "romanticDrive", 1f, false);
            Scribe_Collections.Look(ref this.knownSexualities, "knownSexualities", LookMode.Reference, LookMode.Value, ref this.knownSexualitiesWorkingKeys, ref this.knownSexualitiesWorkingValues);
            Scribe_Collections.Look(ref this.nodeRatings, "nodeRatings", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref this.upbringing, "upbringing");
            Scribe_Values.Look(ref this.lastDateTick, "lastDateTick");
            Scribe_Values.Look(ref this.lastSeenLoverTick, "lastSeenLoverTick");
            Scribe_Values.Look(ref this.familyDrive, "familyDrive", -1f);
            Scribe_Collections.Look(ref this.pregnancyApproachChoices, "pregnancyApproachChoices", LookMode.Reference, LookMode.Value, ref this.pregnancyApproachChoicesWorkingKeys, ref this.pregnancyApproachChoicesWorkingValues, logNullErrors: false);
            Scribe_Collections.Look(ref this.lastDateTickWith, "lastDateTickWith", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref this.relevance, "relevance", LookMode.Reference, LookMode.Value, ref this.relevanceWorkingKeys, ref this.relevanceWorkingValues, logNullErrors: false);
        }

        private List<Pawn> knownSexualitiesWorkingKeys;
        private List<int> knownSexualitiesWorkingValues;
        private List<Pawn> pregnancyApproachChoicesWorkingKeys;
        private List<PregnancyApproach> pregnancyApproachChoicesWorkingValues;
        private List<Pawn> relevanceWorkingKeys;
        private List<float> relevanceWorkingValues;
    }
}
