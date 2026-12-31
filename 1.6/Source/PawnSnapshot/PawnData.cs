using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;
using VEF.Pawns;

namespace PawnSnapshot
{
    public class PawnData : IExposable
    {
        public Name name;
        public PawnKindDef kindDef;
        protected HostilityResponseMode hostilityMode;
        protected Dictionary<Map, Area> allowedAreas = new Dictionary<Map, Area>();
        protected MedicalCareCategory medicalCareCategory;
        protected bool selfTend;
        public long ageBiologicalTicks;
        public long ageChronologicalTicks;
        protected List<TimeAssignmentDef> times;
        protected FoodPolicy foodPolicy;
        // What the pawn may be fed, if it's a baby. Null if vanilla never set it up, which allows everything.
        protected Dictionary<ThingDef, bool> allowedBabyFoodTypes;
        protected ApparelPolicy apparelPolicy;
        protected OutfitForcedHandler forcedHandler;
        protected DrugPolicy drugPolicy;
        protected ReadingPolicy readingPolicy;
        // What the pawn carries in its inventory, like medicine. Null when the pawn had no inventory stock tracker, which
        // keeps the body's own.
        protected Dictionary<InventoryStockGroupDef, InventoryStockEntry> inventoryStock;

        public Faction faction;
        public bool isFactionLeader;
        public List<Thought_Memory> thoughts;
        protected Inspiration inspiration;
        // Null in snapshots taken before it was stored, or if no pawn with the recreation need was captured.
        protected JoyToleranceSet joyTolerances;
        // Used by ideoligions that crave human meat. The default is the same as in Pawn_MindState.
        protected int lastHumanMeatIngestedTick = -99999;
        // The pawn can't start lovin' before this tick. The default is the same as in Pawn_MindState.
        protected int canLovinTick = -99999;
        // Doesn't run down while the mind isn't in a body, the same as for a pawn in a cryptosleep casket.
        protected int guiltyTicksLeft;
        // Who may breastfeed the pawn on their own, if it's a baby. Null if the player didn't change any settings.
        protected Dictionary<Pawn, AutofeedMode> autoFeeders;
        private List<Pawn> autoFeederKeys;
        private List<AutofeedMode> autoFeederValues;
        // The other direction: how the pawn may feed each baby on their own. Babies store this by the caregiver's body.
        // Null if it was never captured, for example in older saves.
        protected Dictionary<Pawn, AutofeedMode> autoFedBabies;
        private List<Pawn> autoFedBabyKeys;
        private List<AutofeedMode> autoFedBabyValues;
        public List<Trait> traits = new List<Trait>();
        protected List<DirectPawnRelation> relations;
        protected Dictionary<DirectPawnRelation, Pawn> otherPawnRelations;
        protected List<Pawn> relatedPawns;
		protected List<SocialMemoryRecord> otherPawnSocialMemories;
        public List<SkillRecord> skills = new List<SkillRecord>();

        public BackstoryDef childhood;
        public BackstoryDef adulthood;

        public string title;
        // The last name before any marriage, which a divorce can bring back.
        public string birthLastName;
        public bool everSeenByPlayer;
        public bool canGetRescuedThought = true;
        public Pawn relativeInvolvedInRescueQuest;
        public MarriageNameChange nextMarriageNameChange;
        public bool hidePawnRelations;
        // The tick romance attempts are allowed again after a failed one.
        public int romanceEnableTick = -1;
        // Parents that no longer exist as pawns, kept by vanilla so that their children still count as siblings.
        protected List<VirtualPawnRelation> virtualRelations;
        protected Dictionary<Pawn, PregnancyApproach> pregnancyApproaches;
        // VEF's own pregnancy approaches, which it keeps apart from vanilla's.
        protected Dictionary<Pawn, PregnancyApproachDef> vefPregnancyApproaches;

        protected Dictionary<WorkTypeDef, int> priorities;
        public GuestStatus guestStatusInt;
        protected PrisonerInteractionModeDef interactionMode;
        protected SlaveInteractionModeDef slaveInteractionMode;
        // Orders that can be enabled together with the interaction mode, like blood feeding and hemogen farming.
        // Null in snapshots taken before they were stored.
        protected List<PrisonerInteractionModeDef> enabledNonExclusiveInteractions;
        public Faction hostFactionInt;
        protected JoinStatus joinStatus;
        protected Faction slaveFactionInt;
        protected string lastRecruiterName;
        protected int lastRecruiterOpinion;
        protected bool hasOpinionOfLastRecruiter;
        protected float lastRecruiterResistanceReduce;
        protected bool releasedInt;
        protected int ticksWhenAllowedToEscapeAgain;
        public IntVec3 spotToWaitInsteadOfEscaping;
        public int lastPrisonBreakTicks = -1;
        public bool everParticipatedInPrisonBreak;
        public float resistance = -1f;
        public float will = -1f;
        public Ideo ideoForConversion;
        protected bool everEnslaved = false;
        public bool getRescuedThoughtOnUndownedBecauseOfPlayer;
        public bool recruitable;

        protected DefMap<RecordDef, float> records = new DefMap<RecordDef, float>();
        protected Battle battleActive;
        protected int battleExitTick;

        protected List<Hediff> savedHediffs = new List<Hediff>();
        protected List<AbilityDef> abilities = new List<AbilityDef>();
        // Cooldowns and charges. Only used for abilities the mind brings with it, as the body keeps its own abilities.
        protected Dictionary<AbilityDef, AbilityState> abilityStates;
        protected Dictionary<AbilityDef, AbilityState> roleAbilityStates;
        protected Dictionary<VEF.Abilities.AbilityDef, VEAbilityState> VEAbilityStates;

        // original pawn data before sleeving
        protected Gender originalGender;
        protected ThingDef originalRace;
        protected XenotypeDef originalXenotypeDef;
        protected string originalXenotypeName;

        public Gender OriginalGender { get => originalGender; set => originalGender = value; }
        public ThingDef OriginalRace { get => originalRace; set => originalRace = value; }
        public XenotypeDef OriginalXenotypeDef { get => originalXenotypeDef; set => originalXenotypeDef = value; }
        public string OriginalXenotypeName { get => originalXenotypeName; set => originalXenotypeName = value; }

        public List<RoyalTitle> royalTitles = new List<RoyalTitle>();
        public Dictionary<Faction, int> favor = new Dictionary<Faction, int>();
        protected Dictionary<Faction, Pawn> heirs = new Dictionary<Faction, Pawn>();
        protected List<Thing> bondedThings = new List<Thing>();
        protected List<FactionPermit> factionPermits = new List<FactionPermit>();
        // The highest title the pawn ever had with each faction. Its rewards are only given for titles above it.
        protected Dictionary<Faction, RoyalTitleDef> highestTitles;
        protected int lastDecreeTicks = -999999;
        protected bool allowRoomRequirements = true;
        protected bool allowApparelRequirements = true;

        protected int? psylinkLevel;
        protected float currentEntropy;
        public bool limitEntropyAmount = true;
        protected float currentPsyfocus = -1f;
        protected float targetPsyfocus = 0.5f;

        protected List<VEF.Abilities.AbilityDef> VEAbilities = new List<VEF.Abilities.AbilityDef>();
        protected Hediff VPE_PsycastAbilityImplant;

        // Ideology
        public Ideo ideo;
        public ColorDef favoriteColor;
        public int joinTick;
        public List<Ideo> previousIdeos;
        public float certainty;
        // How much a baby was exposed to each ideoligion, which decides the one it joins as a child.
        protected List<Pawn_IdeoTracker.IdeoExposureWeight> babyIdeoExposure;
        public Precept_RoleMulti precept_RoleMulti;
        public Precept_RoleSingle precept_RoleSingle;

        // Anomaly
        protected CreepJoinerData creepJoinerData;
        // Set once the pawn's ego was wiped, e.g. by a ghoul transformation. It disables a creep joiner's effects.
        public bool everLostEgo;

        // Biotech
        protected LearningData learningData;

        public List<ModCompatibilityEntry> modCompatibilityEntries = new List<ModCompatibilityEntry>();

        public HeadTypeDef headType;
        public BodyTypeDef bodyType;
        public HairDef hairDef;
        public BeardDef beardDef;
        // Null in snapshots taken before they were stored, or without Ideology.
        public TattooDef faceTattoo;
        public TattooDef bodyTattoo;
        public Color hairColor;
        public Color? skinColorOverride;
        public Color skinColorBase;
        public XenotypeIconDef xenotypeIcon;
        public List<GeneDef> endogenes = new List<GeneDef>();
        public List<GeneDef> xenogenes = new List<GeneDef>();

        public float BioAgeYears => (float)ageBiologicalTicks / GenDate.TicksPerYear;

        public string TitleShort
        {
            get
            {
                if (title != null)
                {
                    return title;
                }
                return adulthood != null ? adulthood.TitleShortFor(OriginalGender)
                    : childhood != null ? childhood.TitleShortFor(OriginalGender) : "";
            }
        }

        protected virtual bool TryCaptureExistingOriginal(Pawn pawn) => false;

		public void CaptureFrom(Pawn pawn, bool captureOriginalInfo, List<string> ignoredTraitDefNames = null, bool captureOthersSocialMemories = false)
        {
            otherPawnSocialMemories = captureOthersSocialMemories ? CaptureOthersSocialMemories(pawn) : null;
            name = GetNameCopy(pawn.Name);
            this.kindDef = pawn.kindDef;
            if (pawn.playerSettings != null)
            {
                hostilityMode = pawn.playerSettings.hostilityResponse;
                allowedAreas = pawn.playerSettings.allowedAreas.CopyDict();
                medicalCareCategory = pawn.playerSettings.medCare;
                selfTend = pawn.playerSettings.selfTend;
            }
            if (pawn.ageTracker != null)
            {
                ageChronologicalTicks = pawn.ageTracker.AgeChronologicalTicks;
                ageBiologicalTicks = pawn.ageTracker.AgeBiologicalTicks;
            }
            foodPolicy = pawn.foodRestriction?.CurrentFoodPolicy;
            allowedBabyFoodTypes = pawn.foodRestriction?.allowedBabyFoodTypes?.CopyDict();
            apparelPolicy = pawn.outfits?.curApparelPolicy;
            if (pawn.outfits?.forcedHandler != null)
            {
                forcedHandler = new OutfitForcedHandler();
                forcedHandler.CopyFrom(pawn.outfits.forcedHandler);
            }
            drugPolicy = pawn.drugs?.CurrentPolicy;
            readingPolicy = pawn.reading?.CurrentPolicy;
            inventoryStock = pawn.inventoryStock?.stockEntries.CopyStockEntries();
            times = pawn.timetable?.times.CopyList();
            thoughts = pawn.needs?.mood?.thoughts?.memories?.Memories.Select(t => t.Clone()).ToList();
            inspiration = pawn.mindState?.inspirationHandler?.CurState.CopyInspiration();
            CaptureMindState(pawn);
            autoFedBabies = CaptureAutoFedBabies(pawn);
            guiltyTicksLeft = pawn.guilt?.guiltyTicksLeft ?? 0;
            // A mind in a body without the recreation need keeps the tolerances stored before.
            if (pawn.needs?.joy != null)
            {
                joyTolerances = pawn.needs.joy.tolerances.CopyTolerances();
            }
            abilityStates = AbilityState.CaptureAll(pawn.abilities?.abilities);
            VEAbilityStates = VEAbilityState.CaptureAll(pawn.GetComp<VEF.Abilities.CompAbilities>()?.LearnedAbilities);
            faction = pawn.Faction;
            // Assigned every time, so re-capturing a former leader into the same data clears it.
            isFactionLeader = pawn.Faction != null && pawn.Faction.leader == pawn;
            traits = new List<Trait>();
            if (pawn.story?.traits != null)
            {
                foreach (var trait in pawn.story.traits.allTraits)
                {
                    // Traits suppressed by the body's genes are still part of the mind. Only those given by genes aren't.
                    if (trait.sourceGene is null)
                    {
                        if (ignoredTraitDefNames != null && ignoredTraitDefNames.Contains(trait.def.defName))
                        {
                            continue;
                        }
                        if (traits.Any(x => x.def == trait.def && x.degree == trait.degree))
                        {
                            continue;
                        }
                        var copy = trait.CopyTrait();
                        // Suppression by traits from genes stays with the body too, so it's only kept for the mind's own traits.
                        copy.suppressedByTrait = trait.Suppressed && IsSuppressedByOwnTrait(trait, pawn.story.traits.allTraits);
                        traits.Add(copy);
                    }
                }
            }

            if (pawn.relations != null)
            {
                everSeenByPlayer = pawn.relations.everSeenByPlayer;
                canGetRescuedThought = pawn.relations.canGetRescuedThought;
                relativeInvolvedInRescueQuest = pawn.relations.relativeInvolvedInRescueQuest;
                nextMarriageNameChange = pawn.relations.nextMarriageNameChange;
                hidePawnRelations = pawn.relations.hidePawnRelations;
                romanceEnableTick = pawn.relations.romanceEnableTick;
                virtualRelations = pawn.relations.virtualRelations.CopyVirtualRelations();
                pregnancyApproaches = pawn.relations.pregnancyApproaches
                    .Where(static x => x.Key != null).ToDictionary(static x => x.Key, static x => x.Value);
                vefPregnancyApproaches = GetVefPregnancyApproaches(pawn.relations)?
                    .Where(static x => x.Key != null && x.Value != null).ToDictionary(static x => x.Key, static x => x.Value);
                relations = pawn.relations.DirectRelations.Where(x => x.def != PawnRelationDefOf.Overseer).ToList();
                otherPawnRelations = new Dictionary<DirectPawnRelation, Pawn>();
                foreach (var rel in pawn.relations.PotentiallyRelatedPawns.ToList())
                {
                    foreach (var otherRelation in rel.relations.directRelations.ToList())
                    {
                        if (otherRelation.otherPawn == pawn && otherRelation.def != PawnRelationDefOf.Overseer)
                        {
                            otherPawnRelations[otherRelation] = rel;
                        }
                    }
                }

                relatedPawns = pawn.relations.PotentiallyRelatedPawns.ToList();
                relatedPawns = relatedPawns.Distinct().ToList();
            }

            skills = new List<SkillRecord>();
            if (pawn.skills?.skills != null)
            {
                foreach (var skill in pawn.skills.skills)
                {
                    skills.Add(new SkillRecord
                    {
                        def = skill.def,
                        levelInt = skill.levelInt,
                        xpSinceLastLevel = skill.xpSinceLastLevel,
                        xpSinceMidnight = skill.xpSinceMidnight,
                        passion = skill.passion,
                    });
                }
            }
            childhood = pawn.story?.Childhood;
            adulthood = pawn.story?.Adulthood;
            title = pawn.story?.title;
            birthLastName = pawn.story?.birthLastName;

            priorities = new Dictionary<WorkTypeDef, int>();
            if (pawn.workSettings != null && pawn.workSettings.priorities != null)
            {
                foreach (WorkTypeDef w in DefDatabase<WorkTypeDef>.AllDefs)
                {
                    priorities[w] = pawn.workSettings.GetPriority(w);
                }
            }
            if (pawn.guest != null)
            {
                guestStatusInt = pawn.guest.GuestStatus;
                interactionMode = pawn.guest.interactionMode;
                slaveInteractionMode = pawn.guest.slaveInteractionMode;
                enabledNonExclusiveInteractions = pawn.guest.enabledNonExclusiveInteractions.CopyList();
                hostFactionInt = pawn.guest.HostFaction;
                joinStatus = pawn.guest.joinStatus;
                slaveFactionInt = pawn.guest.SlaveFaction;
                lastRecruiterName = pawn.guest.lastRecruiterName;
                lastRecruiterOpinion = pawn.guest.lastRecruiterOpinion;
                hasOpinionOfLastRecruiter = pawn.guest.hasOpinionOfLastRecruiter;
                releasedInt = pawn.guest.Released;
                ticksWhenAllowedToEscapeAgain = pawn.guest.ticksWhenAllowedToEscapeAgain;
                spotToWaitInsteadOfEscaping = pawn.guest.spotToWaitInsteadOfEscaping;
                lastPrisonBreakTicks = pawn.guest.lastPrisonBreakTicks;
                everParticipatedInPrisonBreak = pawn.guest.everParticipatedInPrisonBreak;
                resistance = pawn.guest.resistance;
                will = pawn.guest.will;
                ideoForConversion = pawn.guest.ideoForConversion;
                everEnslaved = pawn.guest.EverEnslaved;
                getRescuedThoughtOnUndownedBecauseOfPlayer = pawn.guest.getRescuedThoughtOnUndownedBecauseOfPlayer;
                recruitable = pawn.guest.recruitable;
            }

            if (pawn.records != null)
            {
                records = pawn.records.records.CopyDefMap();
                battleActive = pawn.records.BattleActive;
                battleExitTick = pawn.records.LastBattleTick;
            }
            savedHediffs = new List<Hediff>();
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                if (IsMindHediff(hediff.def))
                {
                    savedHediffs.Add(MakeCopy(hediff, pawn));
                }
            }

            if (captureOriginalInfo)
            {
                if (TryCaptureExistingOriginal(pawn) is false)
                {
                    OriginalRace = pawn.def;
                    OriginalGender = pawn.gender;
                    OriginalXenotypeDef = pawn.genes.xenotype;
                    OriginalXenotypeName = pawn.genes.xenotypeName;
                }
                if (pawn.story is not null)
                {
                    headType = pawn.story.headType;
                    bodyType = pawn.story.bodyType;
                    hairDef = pawn.story.hairDef;
                    hairColor = pawn.story.HairColor;
                    skinColorOverride = pawn.story.skinColorOverride;
                    skinColorBase = pawn.story.SkinColorBase;
                }
                if (pawn.style is not null)
                {
                    beardDef = pawn.style.beardDef;
                    if (ModsConfig.IdeologyActive)
                    {
                        faceTattoo = pawn.style.FaceTattoo;
                        bodyTattoo = pawn.style.BodyTattoo;
                    }
                }
                if (pawn.genes is not null)
                {
                    xenotypeIcon = pawn.genes.iconDef;
                    endogenes = pawn.genes.Endogenes.Select(g => g.def).ToList();
                    xenogenes = pawn.genes.Xenogenes.Select(g => g.def).ToList();
                }
                foreach (var modEntry in ModCompatibilityEntries)
                {
                    modEntry.FetchBodyData(pawn);
                }
            }
            if (ModsConfig.RoyaltyActive && pawn.royalty != null)
            {
                royalTitles = pawn.royalty?.AllTitlesForReading.CopyList();
                favor = pawn.royalty.favor.CopyDict();
                heirs = pawn.royalty.heirs.CopyDict();
                bondedThings = new List<Thing>();
                foreach (Map map in Find.Maps)
                {
                    foreach (Thing thing in map.listerThings.AllThings)
                    {
                        CompBladelinkWeapon comp = thing.TryGetComp<CompBladelinkWeapon>();
                        if (comp != null && comp.CodedPawn == pawn)
                        {
                            bondedThings.Add(thing);
                        }
                    }
                }
                if (pawn.apparel != null)
                {
                    foreach (Apparel gear in pawn.apparel.WornApparel)
                    {
                        CompBladelinkWeapon comp = gear.TryGetComp<CompBladelinkWeapon>();
                        if (comp != null && comp.CodedPawn == pawn)
                        {
                            bondedThings.Add(gear);
                        }
                    }
                }
                if (pawn.equipment != null)
                {
                    foreach (ThingWithComps gear in pawn.equipment.AllEquipmentListForReading)
                    {
                        CompBladelinkWeapon comp = gear.TryGetComp<CompBladelinkWeapon>();
                        if (comp != null && comp.CodedPawn == pawn)
                        {
                            bondedThings.Add(gear);
                        }
                    }
                }
                if (pawn.inventory != null)
                {
                    foreach (Thing gear in pawn.inventory.innerContainer)
                    {
                        CompBladelinkWeapon comp = gear.TryGetComp<CompBladelinkWeapon>();
                        if (comp != null && comp.CodedPawn == pawn)
                        {
                            bondedThings.Add(gear);
                        }
                    }
                }
                factionPermits = pawn.royalty.factionPermits.CopyList();
                highestTitles = pawn.royalty.highestTitles.CopyDict();
                lastDecreeTicks = pawn.royalty.lastDecreeTicks;
                allowRoomRequirements = pawn.royalty.allowRoomRequirements;
                allowApparelRequirements = pawn.royalty.allowApparelRequirements;
            }

            if (ModsConfig.IdeologyActive)
            {
                if (pawn.ideo != null && pawn.Ideo != null)
                {
                    ideo = pawn.Ideo;
                    certainty = pawn.ideo.Certainty;
                    previousIdeos = pawn.ideo.PreviousIdeos.CopyList();
                    joinTick = pawn.ideo.joinTick;
                }
                babyIdeoExposure = pawn.ideo?.babyIdeoExposure.CopyIdeoExposure();
                // Assigned every time, so re-capturing a pawn that lost its role into the same data clears it. A pawn
                // that can't claim roles (like a dummy pawn) never holds the role, so capturing it keeps the stored one.
                if (CanClaimIdeoRoles(pawn))
                {
                    Precept_Role role = GetIdeoRole(pawn);
                    if (role != null || !KeepsStoredIdeoRole(pawn))
                    {
                        precept_RoleMulti = role as Precept_RoleMulti;
                        precept_RoleSingle = role as Precept_RoleSingle;
                        roleAbilityStates = AbilityState.CaptureAll(role?.AbilitiesFor(pawn));
                    }
                }

                if (pawn.story?.favoriteColor != null)
                {
                    favoriteColor = pawn.story.favoriteColor;
                }
            }

            creepJoinerData = pawn.IsCreepJoiner ? CreepJoinerData.CaptureFrom(pawn.creepjoiner) : null;
            everLostEgo = pawn.everLostEgo;
            learningData = ModsConfig.BiotechActive ? LearningData.CaptureFrom(pawn) : null;

            foreach (var modEntry in ModCompatibilityEntries)
            {
                modEntry.FetchData(pawn);
            }
        }

        protected static readonly List<string> activeModIdentifiers;

        private static readonly Dictionary<string, Type> modEntryTypeMap = new Dictionary<string, Type>
        {
            { "Mlie.SYRIndividuality", typeof(IndividualityCompatibilityEntry) },
            { "LovelyDovey.Sex.WithEuterpe", typeof(IntimacyCompatibilityEntry) },
            { "Euterpe.MilkyTitfuck", typeof(LactationExpansionCompatibilityEntry) },
            { PsychologyCompatibilityEntry.ResurrectedId, typeof(PsychologyCompatibilityEntry) },
            { PsychologyCompatibilityEntry.OriginalId, typeof(PsychologyCompatibilityEntry) },
            { "rim.job.world", typeof(RimJobWorldCompatibilityEntry) },
            { "eagleowl.sd.core", typeof(ShameAndDesireCompatibilityEntry) },
            { "vanillaexpanded.skills", typeof(VanillaSkillsExpandedCompatibilityEntry) },
            { "VanillaExpanded.VanillaAspirationsExpanded", typeof(AspirationsCompatibilityEntry) },
            { "VanillaExpanded.VAnomalyEInsanity", typeof(VanillaAnomalyInsanityCompatibilityEntry) },
            { "erdelf.HumanoidAlienRaces", typeof(AlienRacesCompatibilityEntry) }
        };

        static PawnData()
        {
            activeModIdentifiers = modEntryTypeMap
                .Where(entry => ModLister.AnyModActiveNoSuffix([entry.Key]))
                .Select(entry => entry.Key)
                .ToList();
        }

        protected bool initialized = false;
        public List<ModCompatibilityEntry> ModCompatibilityEntries
        {
            get
            {
                modCompatibilityEntries ??= new List<ModCompatibilityEntry>();
                if (!initialized)
                {
                    initialized = true;
                    foreach (var modIdentifier in activeModIdentifiers)
                    {
                        if (!modCompatibilityEntries.Any(existingEntry => existingEntry.modIdentifier == modIdentifier))
                        {
                            var entryType = modEntryTypeMap[modIdentifier];
                            var entry = (ModCompatibilityEntry)Activator.CreateInstance(entryType, modIdentifier);
                            modCompatibilityEntries.Add(entry);
                        }
                    }
                }
                return modCompatibilityEntries.Where(entry => entry.isActive).ToList();
            }
        }

        protected Hediff MakeCopy(Hediff hediff, Pawn pawn)
        {
            var newHediff = HediffMaker.MakeHediff(hediff.def, pawn, hediff.Part);
            newHediff.CopyFrom(hediff);
            return newHediff;
        }

        // Hediffs that belong to the mind instead of the body.
        private static bool IsMindHediff(HediffDef def) => ModsConfig.AnomalyActive && (def == HediffDefOf.Inhumanized || IsCubeHediff(def));

        // The withdrawal and anger only exist along with the interest, and the withdrawal causes errors without it.
        private static bool IsCubeHediff(HediffDef def)
        {
            return def == HediffDefOf.CubeInterest || def == HediffDefOf.CubeWithdrawal || def == HediffDefOf.CubeRage;
        }

        protected Name GetNameCopy(Name other)
        {
            var name = GetNameCopyInt(other);
            return name;
        }

        private Name GetNameCopyInt(Name other)
        {
            if (other is NameTriple nameTriple)
            {
                return new NameTriple(nameTriple.firstInt, nameTriple.nickInt, nameTriple.lastInt);
            }
            else if (other is NameSingle nameSingle)
            {
                return new NameSingle(nameSingle.nameInt);
            }
            if (other != null)
            {
                return other.Clone();
            }
            return null;
        }

        // A dead pawn has no mind state, so the values stored before are kept.
        private void CaptureMindState(Pawn pawn)
        {
            var mindState = pawn.mindState;
            if (mindState == null)
                return;

            lastHumanMeatIngestedTick = mindState.lastHumanMeatIngestedTick;
            canLovinTick = mindState.canLovinTick;
            autoFeeders = mindState.autoFeeders?.Count > 0 ? mindState.autoFeeders.CopyDict() : null;
        }

        // Updates only the values that can't be read from the corpse anymore. Call it right before the pawn dies, so a
        // snapshot updated from the corpse later still has them.
        public void CaptureLostOnDeath(Pawn pawn)
        {
            if (pawn.Dead)
                return;

            CaptureMindState(pawn);
            foreach (var modEntry in ModCompatibilityEntries)
            {
                modEntry.CaptureLostOnDeath(pawn);
            }
        }

        // Takes the values stored by CaptureLostOnDeath from another snapshot of the same mind.
        public void CopyLostOnDeath(PawnData other)
        {
            lastHumanMeatIngestedTick = other.lastHumanMeatIngestedTick;
            canLovinTick = other.canLovinTick;
            autoFeeders = other.autoFeeders?.CopyDict();
            var otherEntries = other.ModCompatibilityEntries;
            foreach (var modEntry in ModCompatibilityEntries)
            {
                var otherEntry = otherEntries.Find(x => x.modIdentifier == modEntry.modIdentifier);
                if (otherEntry != null)
                    modEntry.CopyLostOnDeath(otherEntry);
            }
        }

        // Being downed resets the cooldown, so call this again after adding a hediff that downs the restored pawn.
        public void RestoreLovinCooldown(Pawn pawn)
        {
            pawn.mindState?.canLovinTick = canLovinTick;
        }

        public void RestoreTo(Pawn pawn, PawnRestoreOptions options)
        {
            options.ResolveCurrentPawn = ResolveCurrentPawn;
            RemoveStaleReferences();
            pawn.Name = GetNameCopy(name);
            if (kindDef != null)
            {
                pawn.kindDef = kindDef;
            }
            if (pawn.Faction != faction)
            {
                pawn.SetFaction(faction);
            }
            if (options.RestoreBody)
            {
                RestoreBody(pawn, options);
            }
            PawnComponentsUtility.CreateInitialComponents(pawn);
            PawnComponentsUtility.AddAndRemoveDynamicComponents(pawn);
            RestoreCreepJoiner(pawn, options);
            pawn.everLostEgo = everLostEgo;
            if (isFactionLeader && options.RestoreFactionLeadership && pawn.Faction != null)
            {
                pawn.Faction.leader = pawn;
            }

            if (ModsConfig.RoyaltyActive && options.RestoreRoyalty)
            {
                RestoreRoyalty(pawn);
            }
            if (ModsConfig.IdeologyActive && options.RestoreIdeology)
            {
                RestoreIdeology(pawn, options);
            }

			RestoreThoughts(pawn, options);
            RestoreTraits(pawn, options);

            ResetRelationships(pawn);
            if (options.RestoreRelations)
            {
				ApplyRelations(pawn, options);
            }
            RestoreAbilities(pawn, options);
            AssignSkills(pawn);
            SetStoryData(pawn);
            SetGuestData(pawn);
            SetPawnSettings(pawn);
            SetHediffs(pawn);
            if (ModsConfig.BiotechActive)
                learningData?.RestoreTo(pawn);
            RestoreInspiration(pawn, options);
            RestoreJoyTolerances(pawn);
            RestoreAutoFeeders(pawn);
            if (options.ChangeGlobalState && !options.IsDummyRestoration)
                RestoreAutoFedBabies(pawn);
            if (options.RestoreGuilt && pawn.guilt != null)
                pawn.guilt.guiltyTicksLeft = guiltyTicksLeft;
            // Not set along with the new mind state, since being downed by a restored trait or hediff would reset it.
            RestoreLovinCooldown(pawn);

            foreach (var modEntry in ModCompatibilityEntries)
            {
                modEntry.SetData(pawn, options);
            }
        }

        private void RestoreBody(Pawn pawn, PawnRestoreOptions options)
        {
            if (OriginalGender != Gender.None)
            {
                pawn.gender = OriginalGender;
            }
            pawn.ageTracker.AgeBiologicalTicks = ageBiologicalTicks;
            pawn.ageTracker.RecalculateLifeStageIndex();
            if (pawn.genes != null)
            {
                foreach (var gene in pawn.genes.GenesListForReading.ToList())
                {
                    pawn.genes.RemoveGene(gene);
                }
                foreach (var endo in endogenes)
                {
                    pawn.genes.AddGene(endo, xenogene: false);
                }
                foreach (var xeno in xenogenes)
                {
                    pawn.genes.AddGene(xeno, xenogene: true);
                }
                if (OriginalXenotypeDef != null)
                {
                    pawn.genes.SetXenotypeDirect(OriginalXenotypeDef);
                }
                pawn.genes.xenotypeName = OriginalXenotypeName;
                if (xenotypeIcon != null)
                {
                    pawn.genes.iconDef = xenotypeIcon;
                }
            }
            RestoreAppearance(pawn);
            if (beardDef != null)
            {
                pawn.style.beardDef = beardDef;
            }
            if (ModsConfig.IdeologyActive && options.RestoreTattoos)
            {
                if (faceTattoo != null)
                {
                    pawn.style.FaceTattoo = faceTattoo;
                }
                if (bodyTattoo != null)
                {
                    pawn.style.BodyTattoo = bodyTattoo;
                }
            }
        }

        // Use this instead of setting the story's fields directly, since some mods store parts of the appearance
        // themselves. HAR ignores the story's skin color, for example.
        public void RestoreAppearance(Pawn pawn)
        {
            if (headType != null)
            {
                pawn.story.headType = headType;
            }
            if (bodyType != null)
            {
                pawn.story.bodyType = bodyType;
            }
            if (hairDef != null)
            {
                pawn.story.hairDef = hairDef;
            }
            pawn.story.HairColor = hairColor;
            pawn.story.skinColorOverride = skinColorOverride;
            pawn.story.SkinColorBase = skinColorBase;
            foreach (var modEntry in ModCompatibilityEntries)
            {
                modEntry.SetBodyData(pawn);
            }
        }

        private void RestoreCreepJoiner(Pawn pawn, PawnRestoreOptions options)
        {
            if (ModsConfig.AnomalyActive is false)
            {
                return;
            }
            if (creepJoinerData is null)
            {
                // A creep joiner tracker left on the body by its previous mind would make this pawn a creep joiner
                // with that mind's benefit and downside. Snapshots taken before creep joiner data was stored have
                // a creep joiner kindDef, so those keep the tracker the body has.
                if (pawn.creepjoiner != null && pawn.kindDef is not CreepJoinerFormKindDef)
                {
                    pawn.creepjoiner = null;
                }
                return;
            }
            pawn.creepjoiner ??= new Pawn_CreepJoinerTracker(pawn);
            // Only needed for snapshots that don't have the form stored.
            if (pawn.kindDef is CreepJoinerFormKindDef form)
            {
                pawn.creepjoiner.form = form;
            }
            creepJoinerData.RestoreTo(pawn.creepjoiner);
            // The original form of such a snapshot may be lost, but rendering a creep joiner without a form throws. Use one
            // without its own body graphics, so the pawn keeps its normal body.
            pawn.creepjoiner.form ??= DefDatabase<CreepJoinerFormKindDef>.AllDefsListForReading
                .FirstOrDefault(x => x.bodyTypeGraphicPaths.NullOrEmpty());
            if (options.MarkCreepJoinerDuplicated)
            {
                pawn.creepjoiner.duplicated = true;
            }
        }

        private void SetHediffs(Pawn pawn)
        {
            RemoveMindHediffs(pawn);

            if (savedHediffs != null)
            {
                // Deactivating the cube cures every pawn, but it can't reach a mind that's stored at the time.
                var skipCubeHediffs = savedHediffs.Any(static x => IsCubeHediff(x.def)) && !GoldenCubeExists();
                foreach (var hediff in savedHediffs)
                {
                    if (skipCubeHediffs && IsCubeHediff(hediff.def))
                        continue;
                    var newCopy = MakeCopy(hediff, pawn);
                    pawn.health.AddHediff(newCopy);
                }
            }
        }

        // Removes hediffs that belong to the pawn's mind, for when it's replaced or removed.
        public static void RemoveMindHediffs(Pawn pawn)
        {
            foreach (var hediff in pawn.health.hediffSet.hediffs.ToList())
            {
                // Removing the cube interest also removes the anger, so it may already be gone.
                if (IsMindHediff(hediff.def) && pawn.health.hediffSet.hediffs.Contains(hediff))
                    pawn.health.RemoveHediff(hediff);
            }
        }

        private static bool GoldenCubeExists()
        {
            var cubes = new List<Thing>();
            foreach (var map in Find.Maps)
            {
                ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForDef(ThingDefOf.GoldenCube), cubes);
                if (cubes.Count > 0)
                    return true;
            }
            foreach (var worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (ContainsGoldenCube(worldObject))
                    return true;
            }
            return false;
        }

        private static bool ContainsGoldenCube(WorldObject worldObject)
        {
            List<Thing> things;
            // A travelling gravship isn't a thing holder, although it carries the things and pawns of its map.
            if (worldObject is Gravship gravship)
                things = gravship.Things.Concat(gravship.Pawns).ToList();
            // Maps were already checked.
            else if (worldObject is IThingHolder holder && worldObject is not MapParent { HasMap: true })
                things = ThingOwnerUtility.GetAllThingsRecursively(holder);
            else
                return false;

            if (things.Any(static x => x.def == ThingDefOf.GoldenCube))
                return true;

            // What the things hold themselves. Needed for gravships, and for Vehicle Framework's aerial vehicles, which only
            // report the vehicle and not its cargo.
            var holders = new List<IThingHolder>();
            ThingOwnerUtility.AppendThingHoldersFromThings(holders, things);
            return holders.Any(static x => ThingOwnerUtility.GetAllThingsRecursively(x).Any(static y => y.def == ThingDefOf.GoldenCube));
        }

        // Set directly, since starting it normally would send a letter, reset its duration and check whether it can occur.
        // The mind state was already replaced while restoring thoughts, so the body's previous inspiration is gone.
        private void RestoreInspiration(Pawn pawn, PawnRestoreOptions options)
        {
            if (options.RestoreInspiration is false || inspiration is null)
            {
                return;
            }
            var copy = inspiration.CopyInspiration();
            copy.pawn = pawn;
            pawn.mindState.inspirationHandler.curState = copy;
        }

        // The mind state was already replaced while restoring thoughts, so there are no settings of the previous mind left.
        private void RestoreAutoFeeders(Pawn pawn)
        {
            if (autoFeeders is null)
                return;
            foreach (var autoFeeder in autoFeeders)
            {
                var feeder = ResolveCurrentPawn(autoFeeder.Key);
                if (feeder != null && feeder != pawn)
                    pawn.mindState.autoFeeders[feeder] = autoFeeder.Value;
            }
        }

        private static Dictionary<Pawn, AutofeedMode> CaptureAutoFedBabies(Pawn pawn)
        {
            if (!ModsConfig.BiotechActive)
                return null;

            var result = new Dictionary<Pawn, AutofeedMode>();
            foreach (var baby in PawnsFinder.All_AliveOrDead)
            {
                // Dead pawns have no mind state.
                if (baby.mindState != null && baby.DevelopmentalStage.Baby()
                    && baby.mindState.autoFeeders.TryGetValue(pawn, out var mode))
                {
                    result[baby] = mode;
                }
            }
            return result;
        }

        private void RestoreAutoFedBabies(Pawn pawn)
        {
            if (autoFedBabies is null)
                return;

            // The settings left for this body belong to its previous mind.
            foreach (var other in PawnsFinder.All_AliveOrDead)
            {
                other.mindState?.autoFeeders.Remove(pawn);
            }
            foreach (var (storedBaby, mode) in autoFedBabies)
            {
                var baby = ResolveCurrentPawn(storedBaby);
                if (baby?.mindState != null && baby != pawn && baby.DevelopmentalStage.Baby())
                    baby.mindState.autoFeeders[pawn] = mode;
            }
        }

        private void RestoreJoyTolerances(Pawn pawn)
        {
            if (pawn.needs is null)
            {
                return;
            }
            // The body may not have the need yet, for example if it was an empty sleeve until now.
            pawn.needs.AddOrRemoveNeedsAsAppropriate();
            // The body's own tolerances belong to its previous mind, so they aren't kept.
            pawn.needs.joy?.tolerances = joyTolerances.CopyTolerances() ?? new JoyToleranceSet();
        }

        private void ResetRelationships(Pawn pawn)
        {
            foreach (var rel in pawn.relations.PotentiallyRelatedPawns.ToList())
            {
				if (rel.relations.directRelations.RemoveAll(x => x.otherPawn == pawn && x.def != PawnRelationDefOf.Overseer) > 0)
                {
					rel.relations.GainedOrLostDirectRelation();
                }
            }

            var old = pawn.relations.directRelations.Where(x => x.def == PawnRelationDefOf.Overseer).ToList();
			foreach (var relation in pawn.relations.directRelations)
			{
				if (relation.def != PawnRelationDefOf.Overseer && relation.otherPawn?.relations is not null
					&& old.Any(x => x.otherPawn == relation.otherPawn) is false)
				{
					relation.otherPawn.relations.pawnsWithDirectRelationsWithMe.Remove(pawn);
					relation.otherPawn.relations.GainedOrLostDirectRelation();
				}
			}

			var stillRelatedToMe = pawn.relations.pawnsWithDirectRelationsWithMe
				.Where(x => x.relations?.directRelations.Any(r => r.otherPawn == pawn) is true).ToList();
            // The new tracker starts without them, so the relationship records and partners mustn't keep this pawn.
            pawn.relations.CleanupVirtualRelationReferences();
            RemovePartnersPregnancyApproaches(pawn);
            pawn.relations = new Pawn_RelationsTracker(pawn)
            {
                everSeenByPlayer = everSeenByPlayer,
                canGetRescuedThought = canGetRescuedThought,
                relativeInvolvedInRescueQuest = relativeInvolvedInRescueQuest,
                nextMarriageNameChange = nextMarriageNameChange,
                hidePawnRelations = hidePawnRelations,
                romanceEnableTick = romanceEnableTick
            };
            pawn.relations.directRelations = old;
			foreach (var other in stillRelatedToMe)
			{
				pawn.relations.pawnsWithDirectRelationsWithMe.Add(other);
			}
        }

        // VEF's getter adds an entry to its static dictionary for every tracker it's called on, which is never removed.
        // This one only reads it, so capturing or replacing a tracker without VEF's approaches adds nothing.
        private static Dictionary<Pawn, PregnancyApproachDef> GetVefPregnancyApproaches(Pawn_RelationsTracker tracker)
        {
            return VanillaExpandedFramework_Pawn_RelationsTracker_ExposeData_Patch.pawnPregnancyApproachData
                .TryGetValue(tracker, out var data) ? data?.partners : null;
        }

        private static void RemovePartnersPregnancyApproaches(Pawn pawn)
        {
            foreach (var partner in pawn.relations.pregnancyApproaches.Keys)
            {
                partner?.relations?.pregnancyApproaches.Remove(pawn);
            }
            var vefApproaches = GetVefPregnancyApproaches(pawn.relations);
            if (vefApproaches != null)
            {
                foreach (var partner in vefApproaches.Keys)
                {
                    if (partner?.relations != null)
                        GetVefPregnancyApproaches(partner.relations)?.Remove(pawn);
                }
            }
            // The tracker is replaced, so VEF's entry for it would only keep it alive.
            VanillaExpandedFramework_Pawn_RelationsTracker_ExposeData_Patch.pawnPregnancyApproachData.Remove(pawn.relations);
        }

        // Restored with the direct relations. Altered Carbon restores those itself, so it calls this as well.
        protected void ApplyVirtualRelations(Pawn pawn)
        {
            if (virtualRelations != null)
            {
                foreach (var relation in virtualRelations)
                {
                    if (relation.record != null)
                    {
                        pawn.relations.virtualRelations.Add(new VirtualPawnRelation(relation.def, relation.record, relation.startTicks));
                        relation.record.AddReference(pawn);
                    }
                }
            }
        }

        // Also called by Altered Carbon, the same as ApplyVirtualRelations.
        protected void ApplyPregnancyApproaches(Pawn pawn, Pawn replacedPawn = null)
        {
            // Both partners store the approach, the same way vanilla and VEF set it.
            if (pregnancyApproaches != null)
            {
                foreach (var approach in pregnancyApproaches)
                {
                    var partner = ResolvePregnancyPartner(approach.Key, pawn, replacedPawn);
                    if (partner != null)
                    {
                        pawn.relations.pregnancyApproaches[partner] = approach.Value;
                        partner.relations.pregnancyApproaches[pawn] = approach.Value;
                    }
                }
            }
            if (vefPregnancyApproaches != null)
            {
                foreach (var approach in vefPregnancyApproaches)
                {
                    var partner = ResolvePregnancyPartner(approach.Key, pawn, replacedPawn);
                    if (partner != null)
                    {
                        pawn.relations.GetAdditionalPregnancyApproachData().partners[partner] = approach.Value;
                        partner.relations.GetAdditionalPregnancyApproachData().partners[pawn] = approach.Value;
                    }
                }
            }
        }

        private Pawn ResolvePregnancyPartner(Pawn partner, Pawn pawn, Pawn replacedPawn)
        {
            var resolved = ResolveCurrentPawn(partner);
            if (resolved?.relations is null || resolved == pawn || resolved == replacedPawn)
            {
                return null;
            }
            return resolved;
        }

		private void ApplyRelations(Pawn pawn, PawnRestoreOptions options)
		{
			var replacedPawn = options.ReplacedPawn;
			if (replacedPawn?.relations is not null)
			{
				ReleaseCapturedRelations(replacedPawn);
			}
            if (relations != null)
            {
                foreach (var relation in relations)
                {
					if (relation.otherPawn?.relations is not null && relation.otherPawn != replacedPawn)
                    {
						SnapshotRelationUtility.TryAddDirectRelation(pawn, relation.def, relation.otherPawn, relation.startTicks);
                    }
                }
            }
            if (otherPawnRelations != null)
            {
                foreach (var relation in otherPawnRelations)
                {
					if (relation.Value?.relations is not null && relation.Value != replacedPawn)
                    {
						SnapshotRelationUtility.TryAddDirectRelation(relation.Value, relation.Key.def, pawn, relation.Key.startTicks);
                    }
                }
            }
            ApplyVirtualRelations(pawn);
            if (options.RestorePregnancyApproaches)
                ApplyPregnancyApproaches(pawn, replacedPawn);
			RestoreOthersSocialMemories(pawn);
            if (relatedPawns != null)
            {
                foreach (var otherPawn in relatedPawns)
                {
                    otherPawn?.needs?.mood?.thoughts?.situational.Notify_SituationalThoughtsDirty();
                }
            }
			pawn.needs?.mood?.thoughts.situational.Notify_SituationalThoughtsDirty();
		}

		private List<SocialMemoryRecord> CaptureOthersSocialMemories(Pawn pawn)
		{
			List<SocialMemoryRecord> result = [];
			foreach (var other in PawnsFinder.AllMapsWorldAndTemporary_Alive
				.Concat(PawnsFinder.AllCaravansAndTravellingTransporters_Alive)
				.Distinct())
			{
				if (other == pawn)
				{
					continue;
				}
				var memories = other.needs?.mood?.thoughts.memories.Memories;
				if (memories is null)
				{
					continue;
				}
				result.AddRange(memories.Where(memory => memory is Thought_MemorySocial && memory.otherPawn == pawn).Select(memory => new SocialMemoryRecord { holder = other, memory = memory.Clone() }));
			}
			return result;
		}

		private void RestoreOthersSocialMemories(Pawn pawn)
		{
			if (otherPawnSocialMemories is null)
			{
				return;
			}
			// Holder memories already matched to a record, so each one only accounts for a single record.
			HashSet<Thought_Memory> matched = [];
			// Youngest first, so each record takes the youngest memory that can be it and leaves older ones for older records.
			foreach (var record in otherPawnSocialMemories.OrderBy(record => record.memory.age))
			{
				if (record.holder == pawn || record.holder.Dead)
				{
					continue;
				}
				var memories = record.holder.needs?.mood?.thoughts.memories;
				if (memories is null)
				{
					continue;
				}
				// Skips memories the holder still has, e.g. when restoring onto the pawn they were captured from.
				// Ages only grow, so a memory the holder had at capture is now at least as old as the captured copy.
				// Exact ages can't be compared, since the live memory kept ageing after the capture.
				Thought_Memory existing = null;
				foreach (var memory in memories.Memories)
				{
					if (memory.otherPawn == pawn && memory.def == record.memory.def && memory.age >= record.memory.age
						&& !matched.Contains(memory) && (existing is null || memory.age < existing.age))
					{
						existing = memory;
					}
				}
				if (existing != null)
				{
					matched.Add(existing);
					continue;
				}
				memories.TryGainMemory(record.memory.Clone(), pawn);
			}
		}

		private void ReleaseCapturedRelations(Pawn replacedPawn)
		{
			if (relations is not null)
			{
				foreach (var relation in relations)
				{
					if (relation.otherPawn?.relations is not null)
					{
						SnapshotRelationUtility.TryRemoveDirectRelation(replacedPawn, relation.def, relation.otherPawn);
					}
				}
			}
			if (otherPawnRelations is not null)
			{
				foreach (var relation in otherPawnRelations)
				{
					if (relation.Value?.relations is not null)
					{
						SnapshotRelationUtility.TryRemoveDirectRelation(relation.Value, relation.Key.def, replacedPawn);
					}
				}
			}
		}

        private void SetStoryData(Pawn pawn)
        {
            pawn.story.backstoriesCache = null;
            pawn.story.childhood = childhood;
            pawn.story.adulthood = adulthood;
            pawn.story.title = title;
            // Snapshots taken before it was stored use the current last name.
            pawn.story.birthLastName = birthLastName ?? (name as NameTriple)?.Last;
            if (pawn.records is null)
            {
                pawn.records = new Pawn_RecordsTracker(pawn);
            }
            if (records != null)
            {
                pawn.records.records = records.CopyDefMap();
                pawn.records.battleActive = battleActive;
                pawn.records.battleExitTick = battleExitTick;
            }
        }

        // Vanilla removes references to deleted or discarded objects from pawns as it happens, but a snapshot never
        // gets those notifications. They're removed here before the snapshot is saved or restored onto a pawn.
        private void RemoveStaleReferences()
        {
            RemoveStaleAllowedAreas();
            RemoveStalePolicies();
            RemoveStaleBattle();
            RemoveDiscardedPawns();
            highestTitles?.RemoveAll(static x => x.Key == null || !Find.FactionManager.AllFactionsListForReading.Contains(x.Key));
            bondedThings?.RemoveAll(thing => thing.DestroyedOrNull());
            // Before the roles, since they're checked against the current ideoligion.
            RemoveStaleIdeos();
            RemoveStaleRoles();
            RemoveStaleVirtualRelations();
            // The list is used directly, since the property would also create the entries this snapshot doesn't have yet.
            if (modCompatibilityEntries != null)
            {
                foreach (var modEntry in modCompatibilityEntries)
                {
                    if (modEntry is { isActive: true })
                        modEntry.RemoveStaleReferences();
                }
            }
        }

        // Deleting a policy resets it on every pawn that uses it, so the restored pawn gets the default instead.
        private void RemoveStalePolicies()
        {
            if (foodPolicy != null && !Current.Game.foodRestrictionDatabase.AllFoodRestrictions.Contains(foodPolicy))
                foodPolicy = null;
            if (apparelPolicy != null && !Current.Game.outfitDatabase.AllOutfits.Contains(apparelPolicy))
                apparelPolicy = null;
            if (drugPolicy != null && !Current.Game.drugPolicyDatabase.AllPolicies.Contains(drugPolicy))
                drugPolicy = null;
            if (readingPolicy != null && !Current.Game.readingPolicyDatabase.AllReadingPolicies.Contains(readingPolicy))
                readingPolicy = null;
        }

        // Same as Pawn_RecordsTracker.BattleActive, which vanilla saves instead of the field. The battle log
        // only removes battles long after they've ended, so an ended battle is cleared before it can be removed.
        private void RemoveStaleBattle()
        {
            if (battleActive == null)
                return;
            if (battleExitTick < Find.TickManager.TicksGame)
            {
                battleActive = null;
                return;
            }
            while (battleActive.AbsorbedBy != null)
                battleActive = battleActive.AbsorbedBy;
        }

        // World pawn GC only keeps pawns that living pawns refer to, and discarding a pawn removes it from their
        // relations and memories, so a snapshot can still hold pawns that are no longer part of the game.
        private void RemoveDiscardedPawns()
        {
            relations?.RemoveAll(relation => relation?.otherPawn != null && relation.otherPawn.Discarded);
            otherPawnRelations?.RemoveAll((KeyValuePair<DirectPawnRelation, Pawn> kvp) => kvp.Value != null && kvp.Value.Discarded);
            otherPawnSocialMemories?.RemoveAll(record => record?.holder != null && record.holder.Discarded);
            thoughts?.RemoveAll(thought => thought?.otherPawn != null && thought.otherPawn.Discarded);
            pregnancyApproaches?.RemoveAll(static x => x.Key == null || x.Key.Discarded);
            autoFeeders?.RemoveAll(static x => x.Key == null || x.Key.Discarded);
            autoFedBabies?.RemoveAll(static x => x.Key == null || x.Key.Discarded);
            vefPregnancyApproaches?.RemoveAll(static x => x.Key == null || x.Key.Discarded);
            relatedPawns?.RemoveAll(static x => x == null || x.Discarded);
            heirs?.RemoveAll(static x => x.Key == null || x.Value is { Discarded: true });
        }

        // A record is removed once at most one pawn still refers to it (only through a dev mode action for now).
        private void RemoveStaleVirtualRelations()
        {
            virtualRelations?.RemoveAll(static x => x.record == null
                || !Find.RelationshipRecords.Records.TryGetValue(x.record.ID, out var record) || record != x.record);
        }

        // An ideoligion is removed once no faction has it and no pawn on a map follows it. Snapshots don't count.
        private void RemoveStaleIdeos()
        {
            previousIdeos?.RemoveAll(static x => IsStaleIdeo(x));
            babyIdeoExposure?.RemoveAll(static x => x.ideo == null || IsStaleIdeo(x.ideo));
            if (IsStaleIdeo(ideoForConversion))
                ideoForConversion = null;
            if (!IsStaleIdeo(ideo))
                return;

            // Vanilla also moves the followers of a removed ideoligion to their faction's primary one. It otherwise picks
            // a random one, but this can run while saving, so the player's is used to avoid randomness there.
            ideo = faction?.ideos?.PrimaryIdeo ?? Faction.OfPlayerSilentFail?.ideos?.PrimaryIdeo;
            certainty = ConversionTuning.InitialCertaintyRange.Average;
            joinTick = Find.TickManager.TicksGame;
            previousIdeos?.Remove(ideo);
        }

        private static bool IsStaleIdeo(Ideo ideo) => ideo != null && !Find.IdeoManager.IdeosListForReading.Contains(ideo);

        // A reform can remove a role from the ideoligion, which then no longer offers it or its abilities.
        private void RemoveStaleRoles()
        {
            if (precept_RoleSingle != null && (ideo == null || !ideo.PreceptsListForReading.Contains(precept_RoleSingle)))
                precept_RoleSingle = null;
            if (precept_RoleMulti != null && (ideo == null || !ideo.PreceptsListForReading.Contains(precept_RoleMulti)))
                precept_RoleMulti = null;
        }

        private void RemoveStaleAllowedAreas()
        {
            allowedAreas?.RemoveAll((KeyValuePair<Map, Area> kvp) =>
                kvp.Key == null
                || kvp.Value == null
                || !Find.Maps.Contains(kvp.Key)
                || kvp.Value.Map != kvp.Key
                || !kvp.Value.areaManager.areas.Contains(kvp.Value));
        }

        private void SetPawnSettings(Pawn pawn)
        {
            if (pawn.playerSettings is null)
            {
                pawn.playerSettings = new Pawn_PlayerSettings(pawn);
            }
            pawn.playerSettings.hostilityResponse = hostilityMode;
            pawn.playerSettings.allowedAreas = allowedAreas.CopyDict();
            pawn.playerSettings.medCare = medicalCareCategory;
            pawn.playerSettings.selfTend = selfTend;
            pawn.foodRestriction = new Pawn_FoodRestrictionTracker(pawn);
            pawn.foodRestriction.CurrentFoodPolicy = foodPolicy;
            pawn.foodRestriction.allowedBabyFoodTypes = allowedBabyFoodTypes?.CopyDict();
            pawn.outfits = new Pawn_OutfitTracker(pawn);
            pawn.outfits.curApparelPolicy = apparelPolicy;
            if (forcedHandler != null)
            {
                pawn.outfits.forcedHandler = new OutfitForcedHandler();
                pawn.outfits.forcedHandler.CopyFrom(forcedHandler);
            }
            pawn.drugs = new Pawn_DrugPolicyTracker(pawn);
            pawn.drugs.CurrentPolicy = drugPolicy;
            pawn.reading = new Pawn_ReadingTracker(pawn);
            pawn.reading.CurrentPolicy = readingPolicy;
            if (inventoryStock != null)
            {
                pawn.inventoryStock ??= new Pawn_InventoryStockTracker(pawn);
                pawn.inventoryStock.stockEntries = inventoryStock.CopyStockEntries();
            }
            pawn.ageTracker.AgeChronologicalTicks = ageChronologicalTicks;
            pawn.timetable = new Pawn_TimetableTracker(pawn);

            if (times != null && times.Count == 24)
            {
                pawn.timetable.times = times.CopyList();
            }

            pawn.workSettings = new Pawn_WorkSettings(pawn);
            pawn.workSettings.priorities = new DefMap<WorkTypeDef, int>();
            pawn.Notify_DisabledWorkTypesChanged();
            if (priorities != null)
            {
                foreach (KeyValuePair<WorkTypeDef, int> priority in priorities)
                {
                    if (pawn.WorkTypeIsDisabled(priority.Key) is false)
                    {
                        pawn.workSettings.SetPriority(priority.Key, priority.Value);
                    }
                }
            }
        }

        private void SetGuestData(Pawn pawn)
        {
            if (pawn.guest is null)
            {
                pawn.guest = new Pawn_GuestTracker(pawn);
            }
            pawn.guest.guestStatusInt = guestStatusInt;
            pawn.guest.interactionMode = interactionMode;
            if (pawn.guest.interactionMode is null)
                pawn.guest.interactionMode = PrisonerInteractionModeDefOf.MaintainOnly;

            pawn.guest.slaveInteractionMode = slaveInteractionMode;
            if (enabledNonExclusiveInteractions != null)
                pawn.guest.enabledNonExclusiveInteractions = enabledNonExclusiveInteractions.CopyList();
            pawn.guest.hostFactionInt = hostFactionInt;
            pawn.guest.joinStatus = joinStatus;
            pawn.guest.slaveFactionInt = slaveFactionInt;
            pawn.guest.lastRecruiterName = lastRecruiterName;
            pawn.guest.lastRecruiterOpinion = lastRecruiterOpinion;
            pawn.guest.hasOpinionOfLastRecruiter = hasOpinionOfLastRecruiter;
            pawn.guest.Released = releasedInt;
            pawn.guest.ticksWhenAllowedToEscapeAgain = ticksWhenAllowedToEscapeAgain;
            pawn.guest.spotToWaitInsteadOfEscaping = spotToWaitInsteadOfEscaping;
            pawn.guest.lastPrisonBreakTicks = lastPrisonBreakTicks;
            pawn.guest.everParticipatedInPrisonBreak = everParticipatedInPrisonBreak;
            pawn.guest.resistance = resistance;
            pawn.guest.will = will;
            pawn.guest.ideoForConversion = ideoForConversion;
            pawn.guest.everEnslaved = everEnslaved;
            pawn.guest.recruitable = recruitable;
            pawn.guest.getRescuedThoughtOnUndownedBecauseOfPlayer = getRescuedThoughtOnUndownedBecauseOfPlayer;
        }

        private void AssignSkills(Pawn pawn)
        {
            pawn.skills.skills.Clear();
            if (skills != null)
            {
                foreach (SkillRecord skill in skills)
                {
                    SkillRecord newSkill = new SkillRecord(pawn, skill.def)
                    {
                        passion = skill.passion,
                        levelInt = skill.levelInt,
                        xpSinceLastLevel = skill.xpSinceLastLevel,
                        xpSinceMidnight = skill.xpSinceMidnight
                    };
                    pawn.skills.skills.Add(newSkill);
                }
            }
            // Skills added since the capture (or dropped on load) would otherwise be missing, and GetSkill would return null.
            foreach (SkillDef def in DefDatabase<SkillDef>.AllDefs)
            {
                if (pawn.skills.skills.Any(x => x.def == def) is false)
                    pawn.skills.skills.Add(new SkillRecord(pawn, def));
            }
        }

        private void RestoreAbilities(Pawn pawn, PawnRestoreOptions options)
        {
            var oldAbilities = pawn.abilities?.abilities;
            pawn.abilities = new Pawn_AbilityTracker(pawn);
            if (oldAbilities != null)
            {
                foreach (var ability in oldAbilities)
                {
                    // The ability itself is kept rather than gained again, which would reset its cooldown and charges.
                    if (IsNaturalAbility(pawn, ability.def) || (options.RetainExtraAbility?.Invoke(ability.def) ?? false))
                    {
                        pawn.abilities.abilities.Add(ability);
                    }
                }
            }
            if (options.RestoreCreepJoinerAbilities && pawn.IsCreepJoiner)
            {
                // Vanilla grants these when the creep joiner is generated, so a new body doesn't have them yet.
                GainAbilities(pawn, pawn.creepjoiner.benefit?.abilities);
                GainAbilities(pawn, pawn.creepjoiner.downside?.abilities);
                AbilityState.ApplyAll(abilityStates, pawn.abilities.abilities, pawn.creepjoiner.benefit?.abilities);
                AbilityState.ApplyAll(abilityStates, pawn.abilities.abilities, pawn.creepjoiner.downside?.abilities);
            }
            var compAbilities = pawn.GetComp<VEF.Abilities.CompAbilities>();
            if (compAbilities?.LearnedAbilities != null)
            {
                compAbilities.LearnedAbilities.RemoveAll(x => IsNaturalAbility(pawn, x.def) is false && !(options.RetainLearnedAbility?.Invoke(x.def) ?? false));
            }

            if (options.RestorePsycasts)
            {
                if (ModsConfig.RoyaltyActive)
                {
                    var hediff_Psylink = pawn.GetMainPsylinkSource();
                    if (this.psylinkLevel.HasValue)
                    {
                        if (hediff_Psylink == null)
                        {
                            Hediff_Psylink_TryGiveAbilityOfLevel_Patch.suppress = true;
                            try
                            {
                                hediff_Psylink = HediffMaker.MakeHediff(HediffDefOf.PsychicAmplifier, pawn,
                                    pawn.health.hediffSet.GetBrain()) as Hediff_Psylink;
                                pawn.health.AddHediff(hediff_Psylink);
                            }
                            finally
                            {
                                // Reset even if adding throws, or later psylink levels would never grant psycasts.
                                Hediff_Psylink_TryGiveAbilityOfLevel_Patch.suppress = false;
                            }
                        }
                        var levelOffset = this.psylinkLevel.Value - hediff_Psylink.level;
                        hediff_Psylink.level = (int)Mathf.Clamp(hediff_Psylink.level + levelOffset, hediff_Psylink.def.minSeverity, hediff_Psylink.def.maxSeverity);
                    }
                    else if (hediff_Psylink != null)
                    {
                        pawn.health.RemoveHediff(hediff_Psylink);
                    }

                    pawn.psychicEntropy.currentEntropy = currentEntropy;
                    pawn.psychicEntropy.currentPsyfocus = currentPsyfocus;
                    pawn.psychicEntropy.limitEntropyAmount = limitEntropyAmount;
                    pawn.psychicEntropy.targetPsyfocus = targetPsyfocus;

                    if (VPE_PsycastAbilityImplant?.def != null)
                    {
                        pawn.health.hediffSet.hediffs.RemoveAll(x => x.def == VPE_PsycastAbilityImplant.def);
                        pawn.health.AddHediff(VPE_PsycastAbilityImplant);
                        Traverse.Create(VPE_PsycastAbilityImplant).Field("psylink").SetValue(hediff_Psylink);
                    }
                }

                if (abilities.NullOrEmpty() is false)
                {
                    foreach (var def in abilities)
                    {
                        pawn.abilities.GainAbility(def);
                    }
                    AbilityState.ApplyAll(abilityStates, pawn.abilities.abilities, abilities);
                }

                if (VEAbilities.NullOrEmpty() is false)
                {
                    if (compAbilities != null)
                    {
                        foreach (var ability in VEAbilities)
                        {
                            compAbilities.GiveAbility(ability);
                        }
                        VEAbilityState.ApplyAll(VEAbilityStates, compAbilities.LearnedAbilities, VEAbilities);
                    }
                }
            }
        }

        // Replaces the pawn's traits, except those given by its genes. The body's genes and their traits then suppress the
        // restored ones the same way as if the genes were added to a pawn that already had them.
        public void RestoreTraits(Pawn pawn, PawnRestoreOptions options)
        {
            var traitsToRemove = pawn.story.traits.allTraits.Where(x => x.sourceGene is null).ToList();
            if (options.IgnoredTraitDefNames != null)
            {
                traitsToRemove.RemoveAll(x => options.IgnoredTraitDefNames.Contains(x.def.defName));
            }
            foreach (var trait in traitsToRemove)
            {
                // RemoveTrait ignores suppressed traits, so they'd stay on the body.
                trait.suppressedByTrait = false;
                trait.suppressedByGene = null;
                pawn.story.traits.RemoveTrait(trait, unsuppressConflicts: true);
            }
            RegainGeneTraits(pawn);
            if (traits != null)
            {
                foreach (Trait trait in traits)
                {
                    if (options.IgnoredTraitDefNames != null && options.IgnoredTraitDefNames.Contains(trait.def.defName))
                    {
                        continue;
                    }
                    RestoreTrait(pawn, trait);
                }
            }
        }

        private void RestoreTrait(Pawn pawn, Trait trait)
        {
            var traitSet = pawn.story.traits;
            var copy = trait.CopyTrait();
            var conflictingGeneTraits = traitSet.allTraits.Where(x => x.sourceGene != null && !x.Suppressed && trait.def.CanSuppress(x)).ToList();
            copy.suppressedByTrait = IsSuppressedByOwnTrait(trait, traits)
                || (trait.def.canBeSuppressed && conflictingGeneTraits.Count > 0);

            if (!copy.suppressedByTrait && !IsSuppressedByGene(pawn, trait))
            {
                // Only traits that can't be suppressed get here with conflicts, and suppress the gene's trait instead.
                foreach (var geneTrait in conflictingGeneTraits)
                    geneTrait.suppressedByTrait = true;
                traitSet.GainTrait(copy);
                return;
            }

            // GainTrait rejects a trait if a gene already gives the same one.
            AddSuppressedTrait(pawn, copy);
        }

        // Vanilla only gives these when a gene is added, so a body can be missing them: either its traits were reset, or its
        // mind already had the same trait when the gene was added, which prevents the gene from adding its own.
        public static void RegainGeneTraits(Pawn pawn)
        {
            if (ModsConfig.BiotechActive is false || pawn.genes is null)
            {
                return;
            }
            var traitSet = pawn.story.traits;
            foreach (var gene in pawn.genes.GenesListForReading)
            {
                if (gene.def.forcedTraits is null)
                {
                    continue;
                }
                foreach (var forcedTrait in gene.def.forcedTraits)
                {
                    if (traitSet.allTraits.Any(x => x.sourceGene == gene && x.def == forcedTrait.def && x.degree == forcedTrait.degree))
                    {
                        continue;
                    }
                    var trait = new Trait(forcedTrait.def, forcedTrait.degree) { sourceGene = gene };
                    // GainTrait would let the trait of an overridden gene suppress the one from the gene overriding it.
                    if (gene.Overridden)
                        AddSuppressedTrait(pawn, trait);
                    else
                        traitSet.GainTrait(trait, suppressConflicts: true);
                }
            }
            traitSet.RecalculateSuppression();
        }

        // Adds a trait without GainTrait's checks for conflicts. A suppressed trait has no effects to apply, but as in
        // vanilla, the pawn has its abilities.
        private static void AddSuppressedTrait(Pawn pawn, Trait trait)
        {
            pawn.story.traits.allTraits.Add(trait);
            trait.pawn = pawn;
            pawn.story.traits.RecalculateSuppression();
            var traitAbilities = trait.CurrentData.abilities;
            if (traitAbilities != null && pawn.abilities != null)
            {
                foreach (var ability in traitAbilities)
                    pawn.abilities.GainAbility(ability);
            }
        }

        // Whether another trait that isn't given by a gene suppresses this one, which is the case for both minds and pawns.
        private static bool IsSuppressedByOwnTrait(Trait trait, List<Trait> allTraits)
        {
            return trait.suppressedByTrait
                && allTraits.Any(x => x != trait && x.sourceGene is null && !x.suppressedByTrait && x.def.CanSuppress(trait));
        }

        // Same check as in TraitSet.RecalculateSuppression.
        private static bool IsSuppressedByGene(Pawn pawn, Trait trait)
        {
            return ModsConfig.BiotechActive && pawn.genes != null && pawn.genes.GenesListForReading.Any(gene => gene.Active
                && gene.def.suppressedTraits != null
                && gene.def.suppressedTraits.Any(x => x.def == trait.def && x.degree == trait.degree));
        }

		private void RestoreThoughts(Pawn pawn, PawnRestoreOptions options)
        {
            if (pawn.CanThink())
            {
                for (int num = pawn.needs.mood.thoughts.memories.Memories.Count - 1; num >= 0; num--)
                {
                    pawn.needs.mood.thoughts.memories.RemoveMemory(pawn.needs.mood.thoughts.memories.Memories[num]);
                }

                if (thoughts != null)
                {
                    FilterRestoredThoughts(pawn);
                    foreach (Thought_Memory thought in thoughts)
                    {
						if (thought is Thought_MemorySocial && (thought.otherPawn is null || options.RestoreSocialMemories is false))
                        {
                            continue;
                        }
						var otherPawn = ResolveCurrentPawn(thought.otherPawn);
						if (otherPawn == pawn)
						{
							if (thought is Thought_MemorySocial)
							{
								continue;
							}
							otherPawn = thought.otherPawn;
						}
						pawn.needs.mood.thoughts.memories.TryGainMemory(thought.Clone(), otherPawn);
                    }
                }
                pawn.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();
            }
            pawn.mindState = new Pawn_MindState(pawn) { lastHumanMeatIngestedTick = lastHumanMeatIngestedTick };
        }

        protected virtual void FilterRestoredThoughts(Pawn pawn)
        {
        }

		protected virtual Pawn ResolveCurrentPawn(Pawn pawn) => pawn;

        protected virtual bool CanClaimIdeoRoles(Pawn pawn) => true;

        // The role that belongs to the pawn's mind.
        protected virtual Precept_Role GetIdeoRole(Pawn pawn) => pawn.Ideo?.GetRole(pawn);

        // Whether the stored role is kept when capturing a pawn without one.
        protected virtual bool KeepsStoredIdeoRole(Pawn pawn) => false;

        protected virtual bool CanClaimSingleRole(IdeoRoleInstance chosenPawn) => chosenPawn?.pawn is null || chosenPawn.pawn.Dead;

        protected virtual bool CanCodeBondedWeapons(Pawn pawn) => true;

        private void RestoreIdeology(Pawn pawn, PawnRestoreOptions options)
        {
            pawn.ideo = new Pawn_IdeoTracker(pawn);
            pawn.ideo.babyIdeoExposure = babyIdeoExposure.CopyIdeoExposure();
            if (ideo != null)
            {
                pawn.ideo.ideo = ideo;
                pawn.ideo.certaintyInt = certainty;
                pawn.ideo.previousIdeos = previousIdeos.CopyList();
                pawn.ideo.joinTick = joinTick;
                if (options.RestoreIdeoRoles && CanClaimIdeoRoles(pawn))
                {
                    if (precept_RoleMulti != null)
                    {
                        precept_RoleMulti.chosenPawns ??= new List<IdeoRoleInstance>();
                        // The pawn can already hold the role, e.g. when restoring onto the pawn it was captured from.
                        if (precept_RoleMulti.chosenPawns.Any(x => x.pawn == pawn) is false)
                        {
                            precept_RoleMulti.chosenPawns.Add(new IdeoRoleInstance(precept_RoleMulti)
                            {
                                pawn = pawn
                            });
                        }
                        precept_RoleMulti.FillOrUpdateAbilities();
                        AbilityState.ApplyAll(roleAbilityStates, precept_RoleMulti.AbilitiesFor(pawn));
                    }
                    if (precept_RoleSingle != null && CanClaimSingleRole(precept_RoleSingle.chosenPawn))
                    {
                        precept_RoleSingle.chosenPawn = new IdeoRoleInstance(precept_RoleSingle)
                        {
                            pawn = pawn
                        };
                        precept_RoleSingle.FillOrUpdateAbilities();
                        AbilityState.ApplyAll(roleAbilityStates, precept_RoleSingle.AbilitiesFor(pawn));
                    }
                }
            }

            pawn.story.favoriteColor = favoriteColor;
        }

        private void RestoreRoyalty(Pawn pawn)
        {
            pawn.royalty = new Pawn_RoyaltyTracker(pawn);
            if (royalTitles != null)
            {
                pawn.royalty.titles = new List<RoyalTitle>();
                foreach (var title in royalTitles)
                {
                    var clone = title.Clone();
                    clone.pawn = pawn;
                    pawn.royalty.titles.Add(clone);
                }
            }
            if (heirs != null)
            {
                pawn.royalty.heirs = heirs.CopyDict();
            }

            if (favor != null)
            {
                pawn.royalty.favor = favor.CopyDict();
            }

            if (bondedThings != null && CanCodeBondedWeapons(pawn))
            {
                foreach (Thing bonded in bondedThings)
                {
                    CompBladelinkWeapon comp = bonded.TryGetComp<CompBladelinkWeapon>();
                    if (comp != null)
                    {
                        comp.CodeFor(pawn);
                    }
                }
            }

            if (factionPermits != null)
            {
                pawn.royalty.factionPermits = factionPermits.CopyList();
            }

            pawn.royalty.highestTitles = highestTitles.CopyDict();
            pawn.royalty.lastDecreeTicks = lastDecreeTicks;
            pawn.royalty.allowRoomRequirements = allowRoomRequirements;
            pawn.royalty.allowApparelRequirements = allowApparelRequirements;
        }

        public static bool IsNaturalAbility(Pawn pawn, Def def)
        {
            if (def is AbilityDef ability)
            {
                if (RacialAbilities.IsRacialAbility(pawn.def, ability))
                {
                    return true;
                }
                if (ModsConfig.BiotechActive && pawn.genes != null)
                {
                    foreach (var gene in pawn.genes.GenesListForReading)
                    {
                        if (gene.Active && gene.def.abilities.NullOrEmpty() is false && gene.def.abilities.Contains(ability))
                        {
                            return true;
                        }
                    }
                }
                if (pawn.IsCreepJoiner)
                {
                    if (pawn.creepjoiner.benefit?.abilities.NotNullAndContains(ability) is true
                        || pawn.creepjoiner.downside?.abilities.NotNullAndContains(ability) is true)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void GainAbilities(Pawn pawn, List<AbilityDef> abilityDefs)
        {
            if (abilityDefs is null)
            {
                return;
            }
            foreach (var def in abilityDefs)
            {
                pawn.abilities.GainAbility(def);
            }
        }

        public void ChangeIdeo(Ideo newIdeo, float certainty)
        {
            if (ideo != null)
            {
                previousIdeos ??= new List<Ideo>();
                if (!previousIdeos.Contains(ideo))
                {
                    previousIdeos.Add(ideo);
                }
            }
            ideo = newIdeo;
            joinTick = Find.TickManager.TicksGame;
            this.certainty = certainty;
            precept_RoleSingle = null;
            precept_RoleMulti = null;
        }

        public virtual void ExposeData()
        {
            // Cleaned before saving, so references to objects that aren't in the save aren't written.
            if (Scribe.mode == LoadSaveMode.Saving)
                RemoveStaleReferences();
            Scribe_Deep.Look(ref name, "name", new object[0]);
            Scribe_Values.Look(ref hostilityMode, "hostilityMode");
            Scribe_Collections.Look(ref allowedAreas, "allowedAreas", LookMode.Reference, LookMode.Reference, ref allowedAreasKeys, ref allowedAreasValues);
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && allowedAreas == null)
            {
                allowedAreas = new Dictionary<Map, Area>();
            }
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.ResolvingCrossRefs || Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Area refee = null;
                Scribe_References.Look(ref refee, "areaAllowed");
                if (refee != null && Find.AnyPlayerHomeMap != null)
                {
                    allowedAreas.Add(Find.AnyPlayerHomeMap, refee);
                }
            }
            Scribe_Values.Look(ref medicalCareCategory, "medicalCareCategory", MedicalCareCategory.NoCare, false);
            Scribe_Values.Look(ref selfTend, "selfTend", false, false);
            Scribe_Values.Look(ref ageBiologicalTicks, "ageBiologicalTicks", 0, false);
            Scribe_Values.Look(ref ageChronologicalTicks, "ageChronologicalTicks", 0, false);
            Scribe_Defs.Look(ref originalRace, "race");
            Scribe_Defs.Look(ref kindDef, "kindDef");
            Scribe_References.Look(ref apparelPolicy, "outfit", false);
            Scribe_Deep.Look(ref forcedHandler, "forcedHandler");
            Scribe_References.Look(ref foodPolicy, "foodPolicy", false);
            Scribe_Collections.Look(ref allowedBabyFoodTypes, "allowedBabyFoodTypes", LookMode.Def, LookMode.Value);
            Scribe_References.Look(ref drugPolicy, "drugPolicy", false);
            Scribe_References.Look(ref readingPolicy, "readingPolicy", false);
            Scribe_Collections.Look(ref inventoryStock, "inventoryStock", LookMode.Def, LookMode.Deep, ref inventoryStockKeys, ref inventoryStockValues);

            Scribe_Collections.Look(ref times, "times", LookMode.Def);
            Scribe_Collections.Look(ref thoughts, "thoughts", LookMode.Deep);
            Scribe_Deep.Look(ref inspiration, "inspiration");
            Scribe_Deep.Look(ref joyTolerances, "joyTolerances");
            Scribe_Values.Look(ref lastHumanMeatIngestedTick, "lastHumanMeatIngestedTick", -99999);
            Scribe_Values.Look(ref canLovinTick, "canLovinTick", -99999);
            Scribe_Values.Look(ref guiltyTicksLeft, "guiltyTicksLeft");
            Scribe_Collections.Look(ref autoFeeders, "autoFeeders", LookMode.Reference, LookMode.Value, ref autoFeederKeys, ref autoFeederValues);
            Scribe_Collections.Look(ref autoFedBabies, "autoFedBabies", LookMode.Reference, LookMode.Value, ref autoFedBabyKeys, ref autoFedBabyValues);
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref isFactionLeader, "isFactionLeader", false, false);

            Scribe_Collections.Look(ref skills, "skills", LookMode.Deep);
            Scribe_Defs.Look(ref childhood, "childhood");
            Scribe_Defs.Look(ref adulthood, "adulthood");
            Scribe_Values.Look(ref title, "title", null, false);
            Scribe_Values.Look(ref birthLastName, "birthLastName");
            Scribe_Defs.Look(ref originalXenotypeDef, "originalXenotypeDef");
            Scribe_Values.Look(ref originalXenotypeName, "originalXenotypeName");
            Scribe_Defs.Look(ref headType, "headType");
            Scribe_Defs.Look(ref bodyType, "bodyType");
            Scribe_Defs.Look(ref hairDef, "hairDef");
            Scribe_Defs.Look(ref beardDef, "beardDef");
            Scribe_Values.Look(ref hairColor, "hairColor");
            Scribe_Values.Look(ref skinColorOverride, "skinColorOverride");
            Scribe_Values.Look(ref skinColorBase, "skinColorBase");
            Scribe_Defs.Look(ref xenotypeIcon, "xenotypeIcon");
            Scribe_Collections.Look(ref endogenes, "endogenes", LookMode.Def);
            Scribe_Collections.Look(ref xenogenes, "xenogenes", LookMode.Def);

            Scribe_Collections.Look(ref traits, "traits", LookMode.Deep);
            Scribe_Collections.Look(ref skills, "skills", LookMode.Deep);
            Scribe_Collections.Look(ref relations, "otherPawnRelations", LookMode.Deep);
			Scribe_Collections.Look(ref otherPawnRelations, "otherPawnRelations2", LookMode.Deep, LookMode.Reference, ref relationKeys, ref pawnValues, saveDestroyedValues: true);

            Scribe_Values.Look(ref everSeenByPlayer, "everSeenByPlayer");
            Scribe_Values.Look(ref canGetRescuedThought, "canGetRescuedThought", true);
            Scribe_References.Look(ref relativeInvolvedInRescueQuest, "relativeInvolvedInRescueQuest");
            Scribe_Values.Look(ref nextMarriageNameChange, "nextMarriageNameChange");
            Scribe_Values.Look(ref hidePawnRelations, "hidePawnRelations");
            Scribe_Values.Look(ref romanceEnableTick, "romanceEnableTick", -1);
            Scribe_Collections.Look(ref virtualRelations, "virtualRelations", LookMode.Deep);
            Scribe_Collections.Look(ref pregnancyApproaches, "pregnancyApproaches", LookMode.Reference, LookMode.Value, ref pregnancyApproachKeys, ref pregnancyApproachValues);
            Scribe_Collections.Look(ref vefPregnancyApproaches, "vefPregnancyApproaches", LookMode.Reference, LookMode.Def, ref vefPregnancyApproachKeys, ref vefPregnancyApproachValues);
            Scribe_Collections.Look(ref relatedPawns, "relatedPawns", LookMode.Reference);
			Scribe_Collections.Look(ref otherPawnSocialMemories, "otherPawnSocialMemories", LookMode.Deep);
            Scribe_Collections.Look(ref priorities, "priorities", LookMode.Def, LookMode.Value);
            Scribe_Values.Look(ref guestStatusInt, "guestStatusInt");
            Scribe_Defs.Look(ref interactionMode, "interactionMode");
            Scribe_Defs.Look(ref slaveInteractionMode, "slaveInteractionMode");
            Scribe_Collections.Look(ref enabledNonExclusiveInteractions, "enabledNonExclusiveInteractions", LookMode.Def);
            Scribe_References.Look(ref hostFactionInt, "hostFactionInt");
            Scribe_References.Look(ref slaveFactionInt, "slaveFactionInt");
            Scribe_Values.Look(ref joinStatus, "joinStatus");
            Scribe_Values.Look(ref lastRecruiterName, "lastRecruiterName");
            Scribe_Values.Look(ref lastRecruiterOpinion, "lastRecruiterOpinion");
            Scribe_Values.Look(ref hasOpinionOfLastRecruiter, "hasOpinionOfLastRecruiter");
            Scribe_Values.Look(ref lastRecruiterResistanceReduce, "lastRecruiterResistanceReduce");
            Scribe_Values.Look(ref releasedInt, "releasedInt");
            Scribe_Values.Look(ref ticksWhenAllowedToEscapeAgain, "ticksWhenAllowedToEscapeAgain");
            Scribe_Values.Look(ref spotToWaitInsteadOfEscaping, "spotToWaitInsteadOfEscaping");
            Scribe_Values.Look(ref lastPrisonBreakTicks, "lastPrisonBreakTicks");
            Scribe_Values.Look(ref everParticipatedInPrisonBreak, "everParticipatedInPrisonBreak");
            Scribe_Values.Look(ref resistance, "resistance");
            Scribe_Values.Look(ref will, "will");
            Scribe_References.Look(ref ideoForConversion, "ideoForConversion");
            Scribe_Values.Look(ref everEnslaved, "everEnslaved");
            Scribe_Values.Look(ref recruitable, "recruitable");
            Scribe_Values.Look(ref getRescuedThoughtOnUndownedBecauseOfPlayer, "getRescuedThoughtOnUndownedBecauseOfPlayer");

            Scribe_Deep.Look(ref records, "records");
            Scribe_References.Look(ref battleActive, "battleActive");
            Scribe_Values.Look(ref battleExitTick, "battleExitTick", 0);
            Scribe_Values.Look(ref originalGender, "gender");
            Scribe_Collections.Look(ref savedHediffs, "savedHediffs", LookMode.Deep);
            if (ModsConfig.RoyaltyActive)
            {
                Scribe_Collections.Look(ref favor, "favor", LookMode.Reference, LookMode.Value, ref favorKeys, ref favorValues);
                Scribe_Collections.Look(ref heirs, "heirs", LookMode.Reference, LookMode.Reference, ref heirsKeys, ref heirsValues);
                Scribe_Collections.Look(ref bondedThings, "bondedThings", LookMode.Reference);
                Scribe_Collections.Look(ref royalTitles, "royalTitles", LookMode.Deep);
                Scribe_Collections.Look(ref factionPermits, "permits", LookMode.Deep);
                Scribe_Collections.Look(ref highestTitles, "highestTitles", LookMode.Reference, LookMode.Def, ref highestTitleKeys, ref highestTitleValues);
                Scribe_Values.Look(ref lastDecreeTicks, "lastDecreeTicks", -999999);
                Scribe_Values.Look(ref allowRoomRequirements, "allowRoomRequirements", true);
                Scribe_Values.Look(ref allowApparelRequirements, "allowApparelRequirements", true);
            }
            if (ModsConfig.IdeologyActive)
            {
                Scribe_References.Look(ref ideo, "ideo");
                Scribe_Collections.Look(ref previousIdeos, "previousIdeos", LookMode.Reference);
                Scribe_Defs.Look(ref favoriteColor, "favoriteColor");
                Scribe_Defs.Look(ref faceTattoo, "faceTattoo");
                Scribe_Defs.Look(ref bodyTattoo, "bodyTattoo");
                Scribe_Values.Look(ref joinTick, "joinTick");
                Scribe_Values.Look(ref certainty, "certainty");
                Scribe_Collections.Look(ref babyIdeoExposure, "babyIdeoExposure", LookMode.Deep);
                Scribe_Collections.Look(ref roleAbilityStates, "roleAbilityStates", LookMode.Def, LookMode.Deep, ref roleAbilityStateKeys, ref roleAbilityStateValues);
                Scribe_References.Look(ref precept_RoleSingle, "precept_RoleSingle");
                Scribe_References.Look(ref precept_RoleMulti, "precept_RoleMulti");
            }
            if (ModsConfig.AnomalyActive)
            {
                Scribe_Deep.Look(ref creepJoinerData, "creepJoinerData");
                Scribe_Values.Look(ref everLostEgo, "everLostEgo");
            }
            if (ModsConfig.BiotechActive)
            {
                Scribe_Deep.Look(ref learningData, "learningData");
            }

            Scribe_Values.Look(ref psylinkLevel, "psylinkLevel");
            Scribe_Collections.Look(ref abilities, "abilities", LookMode.Def);
            Scribe_Collections.Look(ref VEAbilities, "VEAbilities", LookMode.Def);
            Scribe_Collections.Look(ref abilityStates, "abilityStates", LookMode.Def, LookMode.Deep, ref abilityStateKeys, ref abilityStateValues);
            Scribe_Collections.Look(ref VEAbilityStates, "VEAbilityStates", LookMode.Def, LookMode.Deep, ref VEAbilityStateKeys, ref VEAbilityStateValues);
            Scribe_Deep.Look(ref VPE_PsycastAbilityImplant, "VPE_PsycastAbilityImplant");

            Scribe_Values.Look(ref currentEntropy, "currentEntropy");
            Scribe_Values.Look(ref currentPsyfocus, "currentPsyfocus");
            Scribe_Values.Look(ref limitEntropyAmount, "limitEntropyAmount");
            Scribe_Values.Look(ref targetPsyfocus, "targetPsyfocus");

            Scribe_Collections.Look(ref modCompatibilityEntries, "modCompatibilityEntries", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                times.CleanupList();
                allowedAreas.CleanupDict();
                thoughts.CleanupList();
                traits.CleanupList();
                relations.CleanupList();
                otherPawnRelations.CleanupDict();
                relatedPawns.CleanupList();
                virtualRelations?.RemoveAll(static x => x.record == null);
                pregnancyApproaches.CleanupDict();
                autoFeeders.CleanupDict();
                autoFedBabies.CleanupDict();
                allowedBabyFoodTypes?.RemoveAll(static x => x.Key == null);
                vefPregnancyApproaches.CleanupDict();
                inventoryStock?.RemoveAll(static x => x.Key == null || x.Value?.thingDef == null);
				otherPawnSocialMemories?.RemoveAll(x => x?.holder is null || x.memory?.def is null);
                skills.CleanupList();
                royalTitles.CleanupList();
                bondedThings.CleanupList();
                factionPermits.CleanupList();
                highestTitles.CleanupDict();
                enabledNonExclusiveInteractions.CleanupList();
                abilities.CleanupList();
                VEAbilities.CleanupList();
                previousIdeos.CleanupList();
                babyIdeoExposure?.RemoveAll(static x => x?.ideo == null);
                abilityStates.CleanupDict();
                roleAbilityStates.CleanupDict();
                VEAbilityStates.CleanupDict();
                // Its def came from a mod that was removed.
                if (inspiration != null && inspiration.def == null)
                    inspiration = null;
                priorities.CleanupDict();
                favor.CleanupDict();
                heirs.CleanupDict();
                savedHediffs.CleanupList();
                modCompatibilityEntries.CleanupList();
                endogenes.CleanupList();
                xenogenes.CleanupList();
            }
        }

        protected List<Map> allowedAreasKeys;

        protected List<Area> allowedAreasValues;

        protected List<Faction> favorKeys = new List<Faction>();
        protected List<int> favorValues = new List<int>();

        protected List<Faction> highestTitleKeys;
        protected List<RoyalTitleDef> highestTitleValues;

        protected List<Faction> heirsKeys = new List<Faction>();
        protected List<Pawn> heirsValues = new List<Pawn>();

        protected List<InventoryStockGroupDef> inventoryStockKeys;
        protected List<InventoryStockEntry> inventoryStockValues;

        protected List<Pawn> pregnancyApproachKeys;
        protected List<PregnancyApproach> pregnancyApproachValues;

        protected List<Pawn> vefPregnancyApproachKeys;
        protected List<PregnancyApproachDef> vefPregnancyApproachValues;

        protected List<AbilityDef> abilityStateKeys;
        protected List<AbilityState> abilityStateValues;

        protected List<AbilityDef> roleAbilityStateKeys;
        protected List<AbilityState> roleAbilityStateValues;

        protected List<VEF.Abilities.AbilityDef> VEAbilityStateKeys;
        protected List<VEAbilityState> VEAbilityStateValues;

        protected List<DirectPawnRelation> relationKeys = new List<DirectPawnRelation>();
        protected List<Pawn> pawnValues = new List<Pawn>();

        public override string ToString()
        {
            return name + " - " + faction;
        }
    }
}
