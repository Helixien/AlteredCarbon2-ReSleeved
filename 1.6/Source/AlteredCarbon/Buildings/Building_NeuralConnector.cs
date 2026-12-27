using RimWorld;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace AlteredCarbon
{
    [HotSwappable]
    [StaticConstructorOnStartup]
    public class Building_NeuralConnector : Building_Enterable, IThingHolderWithDrawnPawn, IThingHolder, IMatrixConnectable
    {
        public enum NeuralConnectorMode
        {
            NotSet, RegisterStack, CreateNeuralPrint, CreateSkilltrainer, CreatePsytrainer
        }

        private NeuralConnectorMode connectorMode;

        public Building_NeuralMatrix ConnectedMatrix => CompAffectedByFacilities.LinkedFacilitiesListForReading.OfType<Building_NeuralMatrix>().FirstOrDefault();
        public Building_NeuralEditor ConnectedEditor => ConnectedMatrix?.GetComp<CompFacility>().LinkedBuildings.OfType<Building_NeuralEditor>().FirstOrDefault();
        private CompAffectedByFacilities _compAffectedByFacilities;
        public CompAffectedByFacilities CompAffectedByFacilities =>
            _compAffectedByFacilities ??= GetComp<CompAffectedByFacilities>();

        private bool initScanner;

        private int fabricationTicksLeft;

        private Effecter effectStart;

        private Effecter effectHusk;

        private bool debugDisableNeedForIngredients;

        private Mote workingMote;

        private Sustainer sustainerWorking;

        private Effecter progressBarEffecter;

        public static readonly Texture2D CancelLoadingIcon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel");

        public static readonly Texture2D Skilltrainer = ContentFinder<Texture2D>.Get("Things/Item/Special/MechSerumNeurotrainer");

        public static readonly CachedTexture InsertPersonIcon = new CachedTexture("UI/Icons/InsertPersonSubcoreScanner");

        private static Dictionary<Rot4, ThingDef> MotePerRotation;

        private const float ProgressBarOffsetZ = -0.8f;

        public CachedTexture InitScannerIcon = new CachedTexture("UI/Gizmos/NeuralInterfacerStart");

        public float HeldPawnDrawPos_Y => DrawPos.y + 1f / 26f;

        public float HeldPawnBodyAngle => Rotation.Opposite.AsAngle;

        public PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundNormal;

        public bool PowerOn => this.TryGetComp<CompPowerTrader>().PowerOn;

        private CompPowerTrader compPower;

        public override Vector3 PawnDrawOffset
        {
            get
            {
                if (Rotation == Rot4.South)
                {
                    return new Vector3(0.5f, 0, 0f);
                }
                else if (Rotation == Rot4.North)
                {
                    return new Vector3(-0.5f, 0, 0.2f);
                }
                else if (Rotation == Rot4.West)
                {
                    return new Vector3(0f, 0, -0.4f);
                }
                else if (Rotation == Rot4.East)
                {
                    return new Vector3(0f, 0, 0.45f);
                }
                return Vector3.zero;
            }
        }

        public Pawn Occupant
        {
            get
            {
                for (int i = 0; i < innerContainer.Count; i++)
                {
                    if (innerContainer[i] is Pawn result)
                    {
                        return result;
                    }
                }
                return null;
            }
        }

        public bool AllRequiredIngredientsLoaded
        {
            get
            {
                if (connectorMode == NeuralConnectorMode.RegisterStack)
                {
                    return true;
                }
                if (!debugDisableNeedForIngredients)
                {
                    for (int i = 0; i < def.building.subcoreScannerFixedIngredients.Count; i++)
                    {
                        if (GetRequiredCountOf(def.building.subcoreScannerFixedIngredients[i].FixedIngredient) > 0)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
        }

        public SubcoreScannerState State
        {
            get
            {
                var occupant = Occupant;
                if (!initScanner && (occupant is null || !PowerOn || ConnectedMatrix is null || ConnectedMatrix.Powered is false))
                {
                    return SubcoreScannerState.Inactive;
                }
                if (occupant != null && connectorMode == NeuralConnectorMode.NotSet)
                {
                    return SubcoreScannerState.Occupied;
                }
                if (!AllRequiredIngredientsLoaded)
                {
                    return SubcoreScannerState.WaitingForIngredients;
                }
                if (occupant == null)
                {
                    return SubcoreScannerState.WaitingForOccupant;
                }
                return SubcoreScannerState.Occupied;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            compPower = GetComp<CompPowerTrader>();
            for (int i = 0; i < def.building.subcoreScannerFixedIngredients.Count; i++)
            {
                def.building.subcoreScannerFixedIngredients[i].ResolveReferences();
            }
        }
        public bool DestroyOccupantBrain => connectorMode == NeuralConnectorMode.CreateSkilltrainer || connectorMode == NeuralConnectorMode.CreatePsytrainer;

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            progressBarEffecter?.Cleanup();
            progressBarEffecter = null;
            effectHusk?.Cleanup();
            effectHusk = null;
            effectStart?.Cleanup();
            effectStart = null;
            if (DestroyOccupantBrain && Occupant != null)
            {
                KillOccupant();
            }
            base.DeSpawn(mode);
        }

        public int GetRequiredCountOf(ThingDef thingDef)
        {
            for (int i = 0; i < def.building.subcoreScannerFixedIngredients.Count; i++)
            {
                if (def.building.subcoreScannerFixedIngredients[i].FixedIngredient == thingDef)
                {
                    int num = innerContainer.TotalStackCountOfDef(def.building.subcoreScannerFixedIngredients[i].FixedIngredient);
                    return (int)def.building.subcoreScannerFixedIngredients[i].GetBaseCount() - num;
                }
            }
            return 0;
        }

        public bool IsRequiredForBills(Pawn pawn, bool includeSuspended = true)
        {
            var neuralEditor = ConnectedEditor;
            if (neuralEditor != null)
            {
                return neuralEditor.billStack.Bills.Any(x => x is Bill_OperateOnStack operateOnStack && operateOnStack.targetThing == pawn
                    && (includeSuspended || x.suspended is false));
            }
            return false;
        }

        // Not used for one of its own modes, so the neural editor can reserve it for pawns that its bills are waiting for.
        public bool IsFreeForBills => connectorMode == NeuralConnectorMode.NotSet && Occupant is null;

        public bool CanBeReservedFor(Pawn pawn)
        {
            return pawn.MapHeld == Map && CanAcceptPawn(pawn) && Map.reachability.CanReach(pawn.PositionHeld, this,
                PathEndMode.InteractionCell, TraverseParms.For(TraverseMode.PassDoors));
        }

        public static bool MustBeCarried(Pawn pawn)
        {
            return pawn.IsPrisonerOfColony || pawn.Downed || pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving) is false;
        }

        public override void SelectPawn(Pawn pawn)
        {
            // The pawn could've been sent here while another connector was reserved for them.
            var connectors = ConnectedMatrix?.LinkedBuildings.OfType<Building_NeuralConnector>() ?? [];
            foreach (var connector in connectors)
            {
                if (connector.selectedPawn == pawn)
                {
                    connector.selectedPawn = null;
                }
            }
            base.SelectPawn(pawn);
        }

        public override AcceptanceReport CanAcceptPawn(Pawn selPawn) => CanAcceptPawn(selPawn, ignoreBillReservation: false);

        private AcceptanceReport CanAcceptPawn(Pawn selPawn, bool ignoreBillReservation)
        {
            if (!selPawn.IsColonist && !selPawn.IsSlaveOfColony && !selPawn.IsPrisonerOfColony)
            {
                return false;
            }
            if (selectedPawn != null && selectedPawn != selPawn && (ignoreBillReservation && IsFreeForBills) is false)
            {
                return false;
            }
            if (!PowerOn)
            {
                return "CannotUseNoPower".Translate();
            }
            var scannerHediff = def.building.subcoreScannerHediff;
            if (scannerHediff is not null && selPawn.health.hediffSet.HasHediff(scannerHediff))
            {
                return "SubcoreScannerPawnHasSickness".Translate(scannerHediff.label);
            }
            // The other modes could be started before the pawn gets here, and some of them kill the pawn.
            if (connectorMode == NeuralConnectorMode.NotSet && IsRequiredForBills(selPawn, includeSuspended: false))
            {
                return true;
            }
            if (State != SubcoreScannerState.WaitingForOccupant)
            {
                switch (State)
                {
                    case SubcoreScannerState.Inactive:
                        return "SubcoreScannerNotInit".Translate();
                    case SubcoreScannerState.WaitingForIngredients:
                        {
                            StringBuilder stringBuilder = new StringBuilder("SubcoreScannerRequiresIngredients".Translate() + ": ");
                            bool flag = false;
                            for (int i = 0; i < def.building.subcoreScannerFixedIngredients.Count; i++)
                            {
                                IngredientCount ingredientCount = def.building.subcoreScannerFixedIngredients[i];
                                int num = innerContainer.TotalStackCountOfDef(ingredientCount.FixedIngredient);
                                int num2 = (int)ingredientCount.GetBaseCount();
                                if (num < num2)
                                {
                                    if (flag)
                                    {
                                        stringBuilder.Append(", ");
                                    }
                                    stringBuilder.Append($"{ingredientCount.FixedIngredient.LabelCap} x{num2 - num}");
                                    flag = true;
                                }
                            }
                            return stringBuilder.ToString();
                        }
                    case SubcoreScannerState.Occupied:
                        return "SubcoreScannerOccupied".Translate();
                }
            }
            else
            {
                var stack = selPawn.GetNeuralStack();
                if ((connectorMode == NeuralConnectorMode.CreateNeuralPrint
                    || connectorMode == NeuralConnectorMode.RegisterStack)
                    && stack is null)
                {
                    return "AC.RequiresNeuralStackInstalled".Translate();
                }
                if (connectorMode == NeuralConnectorMode.RegisterStack
                    && stack.NeuralData.trackedToMatrix == ConnectedMatrix)
                {
                    return "AC.AlreadyRegisteredToMatrix".Translate();
                }
                if (connectorMode == NeuralConnectorMode.CreateSkilltrainer && selPawn.skills.skills.MaxBy(x => x.Level).Level < 10)
                {
                    return "AC.NotSufficientSkillLevels".Translate();
                }
                if (connectorMode == NeuralConnectorMode.CreatePsytrainer)
                {
                    if (GetAllPsycastAbilities(selPawn).Any() is false)
                    {
                        return "AC.NoPsycasterAbilities".Translate();
                    }
                }
                if (selPawn.IsQuestLodger())
                {
                    return "CryptosleepCasketGuestsNotAllowed".Translate();
                }
                if (selPawn.DevelopmentalStage.Baby())
                {
                    return "SubcoreScannerBabyNotAllowed".Translate();
                }
            }
            return true;
        }


        public override void TryAcceptPawn(Pawn pawn)
        {
            if ((bool)CanAcceptPawn(pawn))
            {
                // Can be cleared while the pawn is on the way here.
                selectedPawn = pawn;
                bool num = pawn.DeSpawnOrDeselect();
                if (pawn.holdingOwner != null)
                {
                    pawn.holdingOwner.TryTransferToContainer(pawn, innerContainer);
                }
                else
                {
                    innerContainer.TryAdd(pawn);
                }
                if (num)
                {
                    Find.Selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);
                }
                if (connectorMode != NeuralConnectorMode.NotSet)
                {
                    fabricationTicksLeft = FabricationTicks;
                }
                lastBillWorkTicks = Find.TickManager.TicksGame - 1;
                if (IsRequiredForBills(pawn))
                {
                    // A waiting edit would otherwise undo everything that happened since it was ordered.
                    pawn.GetNeuralData(refresh: true)?.RefreshEditedData();
                }
            }
        }

        public int FabricationTicks
        {
            get
            {
                switch (connectorMode)
                {
                    case NeuralConnectorMode.RegisterStack: return 1600;
                    case NeuralConnectorMode.CreateNeuralPrint: return 12500;
                    case NeuralConnectorMode.CreateSkilltrainer: return 20000;
                    case NeuralConnectorMode.CreatePsytrainer: return 25000;
                    default: return 0;
                }
            }
        }

        public bool CanAcceptIngredient(Thing thing)
        {
            return GetRequiredCountOf(thing.def) > 0;
        }

        public void EjectContents()
        {
            Pawn occupant = Occupant;
            var editor = ConnectedEditor;
            if (editor != null)
            {
                var bills = ConnectedEditor.billStack.Bills.Where(x => x is Bill_OperateOnStack bill
                && bill.targetThing == occupant).ToList();
                foreach (var bill in bills)
                {
                    editor.billStack.Delete(bill);
                }
            }

            if (occupant == null)
            {
                innerContainer.TryDropAll(InteractionCell, Map, ThingPlaceMode.Near);
            }
            else
            {
                if (def.building.subcoreScannerHediff != null)
                {
                    occupant.health?.AddHediff(def.building.subcoreScannerHediff);
                }
                if (DestroyOccupantBrain)
                {
                    KillOccupant();
                }
                for (int num = innerContainer.Count - 1; num >= 0; num--)
                {
                    if (innerContainer[num] is Pawn || innerContainer[num] is Corpse)
                    {
                        innerContainer.TryDrop(innerContainer[num], InteractionCell, Map, ThingPlaceMode.Near, 1, out var _);
                    }
                }
                innerContainer.ClearAndDestroyContents();
            }
            selectedPawn = null;
            initScanner = false;
            connectorMode = NeuralConnectorMode.NotSet;
        }

        private void KillOccupant()
        {
            Pawn occupant = Occupant;
            var stack = occupant.GetNeuralStack();
            if (stack != null)
            {
                stack.preventKill = true;
                occupant.health.RemoveHediff(stack);
            }
            DamageInfo dinfo = new DamageInfo(DamageDefOf.ExecutionCut, 9999f, 999f, -1f, null, occupant.health.hediffSet.GetBrain());
            dinfo.SetIgnoreInstantKillProtection(ignore: true);
            dinfo.SetAllowDamagePropagation(val: false);
            occupant.forceNoDeathNotification = true;
            occupant.TakeDamage(dinfo);
            occupant.forceNoDeathNotification = false;
            ThoughtUtility.GiveThoughtsForPawnExecuted(occupant, null, PawnExecutionKind.Ripscanned);
            Messages.Message("AC.MessagePawnKilledNeuralConnector".Translate(occupant.Named("PAWN")), occupant, MessageTypeDefOf.NegativeHealthEvent);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption floatMenuOption in base.GetFloatMenuOptions(selPawn))
            {
                yield return floatMenuOption;
            }
            if (!selPawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption("CannotEnterBuilding".Translate(this) + ": " + "NoPath".Translate().CapitalizeFirst(), null);
                yield break;
            }
            // A pawn sent by the player takes over the reservation, and the other pawn gets a connector later.
            AcceptanceReport acceptanceReport = CanAcceptPawn(selPawn, ignoreBillReservation: true);
            if (acceptanceReport.Accepted)
            {
                yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption("EnterBuilding".Translate(this), delegate
                {
                    if (connectorMode == NeuralConnectorMode.CreateSkilltrainer || connectorMode == NeuralConnectorMode.CreatePsytrainer)
                    {
                        ShowConfirmationDialog(connectorMode, selPawn);
                    }
                    else
                    {
                        SelectPawn(selPawn);
                    }
                }), selPawn, this);
            }
            else if (!acceptanceReport.Reason.NullOrEmpty())
            {
                yield return new FloatMenuOption("CannotEnterBuilding".Translate(this) + ": " + acceptanceReport.Reason.CapitalizeFirst(), null);
            }
            foreach (var option in GetCarryOptions(selPawn))
            {
                yield return option;
            }
        }

        // Like sending a pawn here, carrying one takes over the reservation.
        private IEnumerable<FloatMenuOption> GetCarryOptions(Pawn carrier)
        {
            if (IsFreeForBills is false || ConnectedEditor is not { } editor || carrier.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)
                || carrier.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) is false)
            {
                yield break;
            }
            foreach (var patient in editor.GetWaitingPatients())
            {
                // The work giver already has an option for the selected pawn, but not while drafted.
                if (patient == selectedPawn && carrier.Drafted is false)
                {
                    continue;
                }
                if (patient.Spawned && MustBeCarried(patient) && CanAcceptPawn(patient, ignoreBillReservation: true)
                    && carrier.CanReserveAndReach(patient, PathEndMode.OnCell, Danger.Deadly, ignoreOtherReservations: true))
                {
                    // The same label as the work giver's option.
                    var label = "PrioritizeGeneric".Translate("AC.CarryingPawnTo".Translate(patient.Named("PAWN")), Label).CapitalizeFirst();
                    yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, delegate
                    {
                        SelectPawn(patient);
                        var job = JobMaker.MakeJob(JobDefOf.CarryToBuilding, this, patient);
                        job.count = 1;
                        carrier.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    }), carrier, this);
                }
            }
        }

        public static bool WasLoadingCancelled(Thing thing)
        {
            if (thing is Building_NeuralConnector { initScanner: false })
            {
                return true;
            }
            return false;
        }

        public override void DynamicDrawPhaseAt(DrawPhase phase, Vector3 drawLoc, bool flip = false)
        {
            base.DynamicDrawPhaseAt(phase, drawLoc, flip);
            var occupant = Occupant;
            if (occupant != null)
            {
                occupant.Drawer.renderer.DynamicDrawPhaseAt(phase, drawLoc + PawnDrawOffset, Rot4.South, neverAimWeapon: true);
            }
        }

        public int lastBillWorkTicks, ticksWithoutPower;

        public override void Tick()
        {
            base.Tick();
            if (MotePerRotation == null)
            {
                MotePerRotation = new Dictionary<Rot4, ThingDef>
            {
                {
                    Rot4.South,
                    AC_DefOf.AC_ConnectorGlow_South
                },
                {
                    Rot4.East,
                    AC_DefOf.AC_ConnectorGlow_East
                },
                {
                    Rot4.West,
                    AC_DefOf.AC_ConnectorGlow_West
                },
                {
                    Rot4.North,
                    AC_DefOf.AC_ConnectorGlow_North
                }
            };
            }
            // Checked before the state, which is inactive without power. The pawn would otherwise stay inside until it's back.
            if (connectorMode == NeuralConnectorMode.NotSet && Occupant is { } patient && IsRequiredForBills(patient) is false)
            {
                EjectContents();
            }
            SubcoreScannerState state = State;
            if (PowerOn is false)
            {
                ticksWithoutPower++;
            }
            else if (ticksWithoutPower > 0)
            {
                ticksWithoutPower = 0;
            }
            var occupant = Occupant;
            if (ticksWithoutPower >= GenDate.TicksPerDay)
            {
                EjectContents();
            }
            if (state == SubcoreScannerState.Occupied)
            {
                occupant.Tick();
                if (connectorMode != NeuralConnectorMode.NotSet && PowerOn && ConnectedMatrix?.Powered is true)
                {
                    lastBillWorkTicks = Find.TickManager.TicksGame;
                    fabricationTicksLeft--;
                    if (fabricationTicksLeft <= 0)
                    {
                        if (connectorMode == NeuralConnectorMode.CreateSkilltrainer)
                        {
                            var skill = GetRandomSkill();
                            var def = ThingDef.Named(ThingDefGenerator_Neurotrainer.NeurotrainerDefPrefix + "_" + skill.def.defName);
                            var skilTrainer = ThingMaker.MakeThing(def);
                            GenPlace.TryPlaceThing(skilTrainer, InteractionCell, Map, ThingPlaceMode.Near);
                            Messages.Message("AC.CreatingSkilltrainerCompleted".Translate(Occupant.Named("PAWN")), Occupant, MessageTypeDefOf.PositiveEvent);
                        }
                        else if (connectorMode == NeuralConnectorMode.CreatePsytrainer)
                        {
                            var selectedAbility = GetRandomPsycastAbility(Occupant);
                            if (selectedAbility != null)
                            {
                                var def = ThingDef.Named(ThingDefGenerator_Neurotrainer.PsytrainerDefPrefix + "_" + selectedAbility.defName);
                                var psyTrainer = ThingMaker.MakeThing(def);
                                GenPlace.TryPlaceThing(psyTrainer, InteractionCell, Map, ThingPlaceMode.Near);
                                Messages.Message("AC.CreatingPsytrainerCompleted".Translate(Occupant.Named("PAWN")), Occupant, MessageTypeDefOf.PositiveEvent);
                            }
                            else
                            {
                                Log.Warning($"Tried to create Psytrainer but no psycast abilities found on {Occupant.Name}");
                            }
                        }
                        else if (connectorMode == NeuralConnectorMode.RegisterStack)
                        {
                            var stack = Occupant.GetNeuralStack();
                            stack.NeuralData.trackedToMatrix = ConnectedMatrix;
                            Messages.Message("AC.RegisteringStackCompleted".Translate(Occupant.Named("PAWN")), Occupant, MessageTypeDefOf.PositiveEvent);
                        }
                        EjectContents();
                        if (this.def.building.subcoreScannerComplete != null)
                        {
                            this.def.building.subcoreScannerComplete.PlayOneShot(this);
                        }
                    }
                }
                if (lastBillWorkTicks >= Find.TickManager.TicksGame)
                {
                    DoWorkEffects();
                }
                else if (Find.TickManager.TicksGame - lastBillWorkTicks >= GenDate.TicksPerDay)
                {
                    EjectContents();
                }
            }
            else
            {
                effectHusk?.Cleanup();
                effectHusk = null;
                progressBarEffecter?.Cleanup();
                progressBarEffecter = null;
            }
            if (state == SubcoreScannerState.Occupied)
            {

            }
            else
            {
                effectStart?.Cleanup();
                effectStart = null;
            }
            compPower.PowerOutput = state == SubcoreScannerState.Occupied && Find.TickManager.TicksGame - lastBillWorkTicks <= 1
                ? 0f - compPower.Props.PowerConsumption
                : 0f - compPower.Props.idlePowerDraw;
        }

        private SkillRecord GetRandomSkill()
        {
            return GetAllValidSkills(Occupant).RandomElement();
        }

        private IEnumerable<SkillRecord> GetAllValidSkills(Pawn pawn)
        {
            return pawn.skills.skills.Where(x => x.Level >= 10);
        }

        private void DoWorkEffects()
        {
            if (def.building.subcoreScannerStartEffect != null)
            {
                if (effectStart == null)
                {
                    effectStart = def.building.subcoreScannerStartEffect.Spawn();
                    effectStart.Trigger(this, new TargetInfo(InteractionCell, Map));
                }
                effectStart.EffectTick(this, new TargetInfo(InteractionCell, Map));
            }

            if (workingMote == null || workingMote.Destroyed)
            {
                workingMote = MoteMaker.MakeAttachedOverlay(this, MotePerRotation[Rotation], PawnDrawOffset);
            }
            workingMote.Maintain();
            if (effectHusk == null)
            {
                var offset = Occupant.Drawer.renderer.BaseHeadOffsetAt(Rot4.South).RotatedBy(HeldPawnBodyAngle);
                effectHusk = AC_DefOf.AC_NeuralConnectorHeadGlow.Spawn(this, base.MapHeld, PawnDrawOffset + offset);
            }
            effectHusk.EffectTick(this, this);
            if (connectorMode != NeuralConnectorMode.NotSet)
            {
                if (progressBarEffecter == null)
                {
                    progressBarEffecter = EffecterDefOf.ProgressBar.Spawn();
                }
                progressBarEffecter.EffectTick(this, TargetInfo.Invalid);
                MoteProgressBar mote = ((SubEffecter_ProgressBar)progressBarEffecter.children[0]).mote;
                mote.progress = 1f - (float)fabricationTicksLeft / (float)FabricationTicks;
                mote.offsetZ = -0.8f;
            }
            if (def.building.subcoreScannerWorking != null)
            {
                if (sustainerWorking == null || sustainerWorking.Ended)
                {
                    sustainerWorking = def.building.subcoreScannerWorking.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
                }
                else
                {
                    sustainerWorking.Maintain();
                }
            }
        }

        private void StartMode(NeuralConnectorMode mode)
        {
            // A pawn can enter for a bill while the menu is open.
            if (Occupant != null)
            {
                return;
            }
            initScanner = true;
            connectorMode = mode;
            // Selected for a bill, not for this mode.
            selectedPawn = null;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }
            if (!initScanner)
            {
                Command_Action command_Action = new Command_Action();
                command_Action.defaultLabel = "SubcoreScannerStart".Translate();
                StringBuilder stringBuilder = new StringBuilder();
                string text = def.building.subcoreScannerFixedIngredients.Select((IngredientCount i) => i.Summary).ToCommaList(useAnd: true);
                stringBuilder.Append("SubcoreScannerStartDesc".Translate(def.label, text));
                command_Action.defaultDesc = stringBuilder.ToString();
                command_Action.icon = InitScannerIcon.Texture;
                command_Action.action = delegate
                {
                    var floatList = new List<FloatMenuOption>();
                    floatList.Add(new FloatMenuOption("AC.RegisterStack".Translate(), delegate
                    {
                        StartMode(NeuralConnectorMode.RegisterStack);
                    }, iconTex: AC_DefOf.AC_ActiveNeuralStack.uiIcon, Color.white));
                    if (AC_DefOf.AC_SkilltrainerProduction.IsFinished)
                    {
                        floatList.Add(new FloatMenuOption("AC.CreateSkilltrainer".Translate(), delegate
                        {
                            StartMode(NeuralConnectorMode.CreateSkilltrainer);
                        }, iconTex: Skilltrainer, Color.white));
                    }
                    if (AC_DefOf.AC_PsytrainerProduction.IsFinished)
                    {
                        floatList.Add(new FloatMenuOption("AC.CreatePsytrainer".Translate(), delegate
                        {
                            StartMode(NeuralConnectorMode.CreatePsytrainer);
                        }, iconTex: Skilltrainer, Color.white));
                    }
                    Find.WindowStack.Add(new FloatMenu(floatList));
                };
                command_Action.activateSound = SoundDefOf.Tick_Tiny;
                command_Action.TryDisableCommand(new CommandInfo
                {
                    lockedProjects = new List<ResearchProjectDef> { AC_DefOf.AC_NeuralDigitalization },
                    building = this
                });
                // The mode would otherwise be used on the pawn that's inside for a bill.
                if (Occupant != null)
                {
                    command_Action.Disable("SubcoreScannerOccupied".Translate());
                }
                yield return command_Action;
            }
            else if (SelectedPawn == null)
            {
                Command_Action command_Action2 = new Command_Action();
                command_Action2.defaultLabel = "InsertPerson".Translate() + "...";
                command_Action2.defaultDesc = "InsertPersonSubcoreScannerDesc".Translate(def.label);
                command_Action2.icon = InsertPersonIcon.Texture;
                command_Action2.action = delegate
                {
                    List<FloatMenuOption> list = new List<FloatMenuOption>();
                    IReadOnlyList<Pawn> allPawnsSpawned = Map.mapPawns.AllPawnsSpawned;
                    for (int j = 0; j < allPawnsSpawned.Count; j++)
                    {
                        Pawn pawn = allPawnsSpawned[j];
                        AcceptanceReport acceptanceReport = CanAcceptPawn(pawn);
                        if (!acceptanceReport.Accepted)
                        {
                            if (!acceptanceReport.Reason.NullOrEmpty())
                            {
                                list.Add(new FloatMenuOption(pawn.LabelShortCap + ": " + acceptanceReport.Reason, null, pawn, Color.white));
                            }
                        }
                        else
                        {
                            if (connectorMode == NeuralConnectorMode.CreateSkilltrainer || connectorMode == NeuralConnectorMode.CreatePsytrainer)
                            {
                                list.Add(new FloatMenuOption(pawn.LabelShortCap + " (" + (connectorMode == NeuralConnectorMode.CreateSkilltrainer ?
                                    GetAllValidSkills(pawn).Select(x => x.def.skillLabel) :
                                    GetAllPsycastAbilities(pawn).Select(x => x.LabelCap.ToString()).ToList()).ToStringSafeEnumerable() + ")", delegate
                                {
                                    ShowConfirmationDialog(connectorMode, pawn);
                                }, pawn, Color.white));
                            }
                            else
                            {
                                list.Add(new FloatMenuOption(pawn.LabelShortCap, delegate
                                {
                                    SelectPawn(pawn);
                                }, pawn, Color.white));
                            }
                        }
                    }
                    if (!list.Any())
                    {
                        list.Add(new FloatMenuOption("NoExtractablePawns".Translate(), null));
                    }
                    Find.WindowStack.Add(new FloatMenu(list));
                };
                if (!PowerOn)
                {
                    command_Action2.Disable("NoPower".Translate().CapitalizeFirst());
                }
                else if (State == SubcoreScannerState.WaitingForIngredients)
                {
                    StringBuilder stringBuilder2 = new StringBuilder("SubcoreScannerWaitingForIngredientsDesc".Translate().CapitalizeFirst() + ":\n");
                    AppendIngredientsList(stringBuilder2);
                    command_Action2.Disable(stringBuilder2.ToString());
                }
                command_Action2.TryDisableCommand(new CommandInfo
                {
                    lockedProjects = new List<ResearchProjectDef> { AC_DefOf.AC_NeuralDigitalization },
                    building = this
                });
                yield return command_Action2;
            }
            if (initScanner)
            {
                Command_Action command_Action3 = new Command_Action();
                command_Action3.defaultLabel = ((State == SubcoreScannerState.Occupied) ? "CommandCancelSubcoreScan".Translate() : "CommandCancelLoad".Translate());
                command_Action3.defaultDesc = ((State == SubcoreScannerState.Occupied) ? "CommandCancelSubcoreScanDesc".Translate() : "CommandCancelLoadDesc".Translate());
                command_Action3.icon = CancelLoadingIcon;
                command_Action3.action = delegate
                {
                    if (State == SubcoreScannerState.Occupied && (connectorMode == NeuralConnectorMode.CreateSkilltrainer || connectorMode == NeuralConnectorMode.CreatePsytrainer))
                    {
                        ShowCancelConfirmationDialog(connectorMode);
                    }
                    else
                    {
                        EjectContents();
                    }
                };
                command_Action3.activateSound = SoundDefOf.Designate_Cancel;
                yield return command_Action3;
            }

            var editor = ConnectedEditor;
            if (editor != null)
            {
                var cancelDuplication = editor.GetCancelGizmo("AC.CancelStackDuplication".Translate(),
                    "AC.CancelStackDuplicationDesc".Translate(), AC_DefOf.AC_DuplicateNeuralStack);
                if (cancelDuplication != null)
                {
                    yield return cancelDuplication;
                }

                var cancelEditing = editor.GetCancelGizmo("AC.CancelStackEdit".Translate(),
                    "AC.CancelStackEditDesc".Translate(), AC_DefOf.AC_EditActiveNeuralStack);
                if (cancelEditing != null)
                {
                    yield return cancelEditing;
                }
            }

            if (!DebugSettings.ShowDevGizmos)
            {
                yield break;
            }
            if (State == SubcoreScannerState.Occupied)
            {
                Command_Action command_Action4 = new Command_Action();
                command_Action4.defaultLabel = "DEV: Complete";
                command_Action4.action = delegate
                {
                    fabricationTicksLeft = 0;
                };
                yield return command_Action4;
            }
            Command_Action command_Action5 = new Command_Action();
            command_Action5.defaultLabel = (debugDisableNeedForIngredients ? "DEV: Enable Ingredients" : "DEV: Disable Ingredients");
            command_Action5.action = delegate
            {
                debugDisableNeedForIngredients = !debugDisableNeedForIngredients;
            };
            yield return command_Action5;
        }

        public override string GetInspectString()
        {
            StringBuilder stringBuilder = new StringBuilder();
            stringBuilder.Append(base.GetInspectString());
            switch (State)
            {
                case SubcoreScannerState.WaitingForIngredients:
                    stringBuilder.AppendLineIfNotEmpty();
                    stringBuilder.Append("SubcoreScannerWaitingForIngredients".Translate());
                    AppendIngredientsList(stringBuilder);
                    break;
                case SubcoreScannerState.WaitingForOccupant:
                    stringBuilder.AppendLineIfNotEmpty();
                    if (selectedPawn != null && innerContainer.Count == 0)
                    {
                        stringBuilder.Append("WaitingForPawn".Translate(selectedPawn.Named("PAWN")).Resolve());
                    }
                    break;
                case SubcoreScannerState.Occupied:
                    if (connectorMode != NeuralConnectorMode.NotSet)
                    {
                        stringBuilder.AppendLineIfNotEmpty();
                        if (connectorMode == NeuralConnectorMode.RegisterStack)
                        {
                            stringBuilder.Append("AC.RegisteringStack".Translate(selectedPawn.Named("PAWN")).Resolve());
                        }
                        else if (connectorMode == NeuralConnectorMode.CreateSkilltrainer)
                        {
                            stringBuilder.Append("AC.CreatingSkillTrainer".Translate(selectedPawn.Named("PAWN")).Resolve());
                        }
                        else if (connectorMode == NeuralConnectorMode.CreatePsytrainer)
                        {
                            stringBuilder.Append("AC.CreatingPsytrainer".Translate(selectedPawn.Named("PAWN")).Resolve());
                        }
                        stringBuilder.AppendLineIfNotEmpty();
                        stringBuilder.Append("DurationLeft".Translate(fabricationTicksLeft.ToStringTicksToPeriod()).Resolve());
                    }
                    break;
            }
            return stringBuilder.ToString().TrimEndNewlines();
        }

        private void AppendIngredientsList(StringBuilder sb)
        {
            for (int i = 0; i < def.building.subcoreScannerFixedIngredients.Count; i++)
            {
                IngredientCount ingredientCount = def.building.subcoreScannerFixedIngredients[i];
                int num = innerContainer.TotalStackCountOfDef(ingredientCount.FixedIngredient);
                int num2 = (int)ingredientCount.GetBaseCount();
                sb.AppendInNewLine($" - {ingredientCount.FixedIngredient.LabelCap} {num} / {num2}");
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initScanner, "initScanner", defaultValue: false);
            Scribe_Values.Look(ref fabricationTicksLeft, "fabricationTicksLeft", 0);
            Scribe_Values.Look(ref connectorMode, "connectorMode");
            Scribe_Values.Look(ref lastBillWorkTicks, "lastBillWorkTicks");
            Scribe_Values.Look(ref ticksWithoutPower, "ticksWithoutPower");
        }

        private List<AbilityDef> GetAllVanillaPsycastAbilities(Pawn pawn)
        {
            return pawn.abilities.abilities.Where(x => x.def.IsPsycast).Select(x => x.def).ToList();
        }

        private List<VEF.Abilities.AbilityDef> GetAllVEFPsycastAbilities(Pawn pawn)
        {
            var compAbilities = pawn.GetComp<VEF.Abilities.CompAbilities>();
            if (compAbilities?.LearnedAbilities != null)
            {
                return compAbilities.LearnedAbilities.Where(x => NeuralData.IsPsycastAbility(x.def)).Select(x => x.def).ToList();
            }
            return new List<VEF.Abilities.AbilityDef>();
        }

        private List<Def> GetAllPsycastAbilities(Pawn pawn)
        {
            var vanillaAbilities = GetAllVanillaPsycastAbilities(pawn);
            var vefAbilities = GetAllVEFPsycastAbilities(pawn);
            
            var allAbilities = new List<Def>();
            allAbilities.AddRange(vanillaAbilities.Cast<Def>());
            allAbilities.AddRange(vefAbilities.Cast<Def>());
            
            return allAbilities;
        }

        private Def GetRandomPsycastAbility(Pawn pawn)
        {
            var allAbilities = GetAllPsycastAbilities(pawn);
            if (allAbilities.Any())
            {
                return allAbilities.RandomElement();
            }
            return null;
        }

        private void ShowConfirmationDialog(NeuralConnectorMode mode, Pawn selPawn)
        {
            if (mode == NeuralConnectorMode.CreateSkilltrainer)
            {
                var skillList = GetAllValidSkills(selPawn).Select(x => x.def.skillLabel);
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("AC.ConfirmSkilltrainerPawn".Translate(
                    selPawn.Named("PAWN"), skillList.ToLineList("- ")), delegate
                {
                    SelectPawn(selPawn);
                }, destructive: true));
            }
            else if (mode == NeuralConnectorMode.CreatePsytrainer)
            {
                var allAbilities = GetAllPsycastAbilities(selPawn).Select(x => x.LabelCap.ToString()).ToList();
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("AC.ConfirmPsytrainerPawn".Translate(
                    selPawn.Named("PAWN"), allAbilities.ToLineList("- ")), delegate
                {
                    SelectPawn(selPawn);
                }, destructive: true));
            }
        }

        private void ShowCancelConfirmationDialog(NeuralConnectorMode mode)
        {
            var translationKey = mode == NeuralConnectorMode.CreateSkilltrainer ? "AC.ConfirmCancelSkilltrainerPawn" : "AC.ConfirmCancelPsytrainerPawn";
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(translationKey.Translate(Occupant.Named("PAWN")), EjectContents, destructive: true));
        }
    }
}
