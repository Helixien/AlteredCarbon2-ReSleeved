using RimWorld;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;

namespace AlteredCarbon
{
    [HotSwappable]
    public class Hediff_RemoteStack : Hediff_Implant
    {
        public NeuralData originalPawnData;
        public Hediff_NeuralStack sourceHediff;
        public NeuralStack sourceStack;
        private bool wasEmptySleeve;
        // Set if the mind of a stack item has a role that the sleeve couldn't take over, or already had itself.
        public bool roleWithheld;
        // Roles the sleeve already had when the needlecast started.
        public List<Precept_Role> sleeveRoles;
        public RJWHeroStatus rjwHeroStatus;
        public INeedlecastable Source
        {
            get
            {
                if (sourceStack != null)
                {
                    return sourceStack;
                }
                return sourceHediff;
            }
        }

        public static bool lookingForConnectStatus;
        public ConnectStatus GetConnectStatus(INeedlecastable needlecastable)
        {
            lookingForConnectStatus = true;
            var excludedHediffs = new List<HediffDef>
            {
                AC_DefOf.AC_EmptySleeve, AC_DefOf.AC_CryptoStasis
            };
            var removedHedifs = new List<Hediff>();
            foreach (var hediffDef in excludedHediffs)
            {
                var hediff = pawn.GetHediff(hediffDef);
                if (hediff != null)
                {
                    removedHedifs.Add(hediff);
                    pawn.health.hediffSet.hediffs.Remove(hediff);
                }
            }
            pawn.health.capacities.Notify_CapacityLevelsDirty();
            var status = GetStatusInternal(needlecastable);
            foreach (var removed in removedHedifs)
            {
                pawn.health.hediffSet.hediffs.Add(removed);
            }
            pawn.health.capacities.Notify_CapacityLevelsDirty();
            lookingForConnectStatus = false;
            return status;
        }

        private ConnectStatus GetStatusInternal(INeedlecastable needlecastable)
        {
            if (pawn.Faction != Faction.OfPlayer && pawn.IsPrisonerOfColony is false
                && pawn.IsSlaveOfColony is false && pawn.IsEmptySleeve() is false)
            {
                return ConnectStatus.SwitchedFaction;
            }
            if (pawn.health.capacities.CanBeAwake is false)
            {
                return ConnectStatus.LowConscioussness;
            }
            if (pawn.Dead)
            {
                return ConnectStatus.TargetDead;
            }
            else if (pawn.IsLost())
            {
                return ConnectStatus.Lost;
            }
            if (needlecastable is Hediff_NeuralStack hediff)
            {
                if (hediff.pawn.Dead)
                {
                    return ConnectStatus.CasterDead;
                }
                else if (hediff.pawn.IsLost())
                {
                    return ConnectStatus.Lost;
                }
            }
            else if (needlecastable is NeuralStack stack)
            {
                if (stack.ParentHolder is not CompNeuralCache comp)
                {
                    return ConnectStatus.ConnectionDisrupted;
                }
                else if (stack.Destroyed)
                {
                    return ConnectStatus.ConnectionDisrupted;
                }
                else
                {
                    var matrix = comp.parent.GetConnectedMatrix();
                    if (matrix is null || stack.NeuralData.trackedToMatrix != matrix)
                    {
                        return ConnectStatus.ConnectionDisrupted;
                    }
                }
            }
            if (Needlecasted)
            {
                var matrix = GetSourceMatrix();
                if (matrix is null || needlecastable.NeuralData.trackedToMatrix != matrix)
                {
                    return ConnectStatus.NoConnectedMatrix;
                }
                else if (matrix.Powered is false)
                {
                    return ConnectStatus.MatrixHasNoPower;
                }
            }

            if (!InNeedlecastingRange(needlecastable.ThingHolder))
            {
                return ConnectStatus.OutOfRange;
            }

            return ConnectStatus.Connectable;
        }

        public bool InNeedlecastingRange(Thing source)
        {
            var matrices = Find.Maps.SelectMany(x => x.listerThings.GetThingsOfType<Building_NeuralMatrix>()).ToList();
            var pawnTile = GetPawnTile();
            if (pawnTile != -1)
            {
                foreach (var mat in matrices)
                {
                    if (mat.Powered)
                    {
                        var rangeCovered = mat.NeedleCastRange();
                        var distance = Find.WorldGrid.ApproxDistanceInTiles(mat.Tile, pawnTile);
                        var distance2 = Find.WorldGrid.ApproxDistanceInTiles(mat.Tile, source.Tile);
                        if (distance <= rangeCovered && distance2 <= rangeCovered)
                        {
                            return true;
                        }
                    }
                }
                return false;
            }
            return true;
        }

        public int GetPawnTile()
        {
            if (ModCompatibility.VehicleFrameworkIsActive && ModCompatibility.TryGetVehicleTile(pawn, out var tile))
            {
                return tile;
            }
            return pawn.Tile;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref originalPawnData, "originalPawnData");
            Scribe_References.Look(ref sourceHediff, "sourceHediff");
            Scribe_References.Look(ref sourceStack, "sourceStack");
            Scribe_Values.Look(ref wasEmptySleeve, "wasEmptySleeve");
            Scribe_Values.Look(ref roleWithheld, "roleWithheld");
            Scribe_Collections.Look(ref sleeveRoles, "sleeveRoles", LookMode.Reference);
            Scribe_Deep.Look(ref rjwHeroStatus, "rjwHeroStatus");
            Scribe_Deep.Look(ref pawnOwnership, "pawnOwnership", pawn);
            if (Source is Hediff_NeuralStack stack)
            {
                Scribe_Deep.Look(ref sourceOwnership, "sourceOwnership", stack.pawn);
            }
        }

        public bool Needlecasted => sourceHediff != null || sourceStack != null;

        public override void PostRemoved()
        {
            base.PostRemoved();
            if (Needlecasted)
            {
                EndNeedlecasting(ConnectStatus.OutOfRange);
            }
        }

        public void Needlecast(INeedlecastable needlecastable)
        {
            AC_Utils.DebugMessage("Starting needlecasting from " + needlecastable + " to " + pawn.GetFullName());
            HediffSet_DirtyCache_Patch.looking = true;
            wasEmptySleeve = pawn.IsEmptySleeve();
			if (pawn.jobs?.curDriver is not null && pawn.jobs.curDriver.asleep is false
				&& pawn.CurrentBed() is not Building_SleeveCasket)
            {
                pawn.jobs.StopAll();
            }
            if (wasEmptySleeve)
            {
                Messages.Message("AC.PawnStartedNeedlecastingIntoEmptySleeve".Translate(needlecastable.NeuralData.name.ToStringShort), pawn, MessageTypeDefOf.NeutralEvent);
            }
            else
            {
                Messages.Message("AC.PawnStartedNeedlecastingIntoOtherPawn".Translate(needlecastable.NeuralData.name.ToStringShort, pawn), pawn, MessageTypeDefOf.NeutralEvent);
            }
            var needlePawnData = new NeuralData();
            originalPawnData = new NeuralData();
            AC_Utils.DebugMessage("Copying remote pawn");
            originalPawnData.CopyFromPawn(pawn, needlecastable.NeuralData.sourceStack);
            originalPawnData.hostPawn = null;
            AC_Utils.DebugMessage("Done copying remote pawn");
            sleeveRoles = GetAssignedRoles();
            pawnOwnership = pawn.ownership.Clone();
            pawn.ownership.UnclaimAll();

            if (needlecastable is Hediff_NeuralStack source)
            {
                this.sourceHediff = source;
                needlePawnData.CopyFromPawn(source.Pawn, source.SourceStack, copyRaceGenderInfo: true);
            }
            else if (needlecastable is NeuralStack stack)
            {
                this.sourceStack = stack;
                needlePawnData.CopyDataFrom(stack.NeuralData);
            }
            AC_Utils.DebugMessage("Overwriting remote pawn");
			AlteredCarbonManager.Instance.suppressBodyChangeRegistration = true;
			try
			{
				needlePawnData.OverwritePawn(pawn);
			}
			finally
			{
				AlteredCarbonManager.Instance.suppressBodyChangeRegistration = false;
			}
            // An implanted stack's own body keeps the role during the needlecast, so this only matters for stack items.
            var sourceData = sourceStack?.NeuralData;
            var role = (Precept_Role)sourceData?.precept_RoleSingle ?? sourceData?.precept_RoleMulti;
            roleWithheld = role != null && (sleeveRoles.Contains(role) || role.IsAssigned(pawn) is false);
            AC_Utils.DebugMessage("Done overwriting remote pawn");

            Recipe_InstallNeuralStack.ApplyThoughts(pawn, needlePawnData);
            HediffSet_DirtyCache_Patch.looking = false;

            if (needlecastable is Hediff_NeuralStack source2)
            {
                sourceOwnership = source2.Pawn.ownership.Clone();
                source2.Pawn.ownership.UnclaimAll();
                TransferOwnership(sourceOwnership, pawn.ownership);
            }

            //pawn.health.hediffSet.DirtyCache();
        }


        private Pawn_Ownership pawnOwnership;
        private Pawn_Ownership sourceOwnership;

        public void TransferOwnership(Pawn_Ownership from, Pawn_Ownership to)
        {
            if (from is null || to is null) return;

            if (from.OwnedBed != null)
            {
                to.ClaimBedIfNonMedical(from.OwnedBed);
            }
            if (from.AssignedThrone != null)
            {
                to.ClaimThrone(from.AssignedThrone);
            }
            if (from.AssignedMeditationSpot != null)
            {
                to.ClaimMeditationSpot(from.AssignedMeditationSpot);
            }
            if (from.AssignedDeathrestCasket != null)
            {
                to.ClaimDeathrestCasket(from.AssignedDeathrestCasket);
            }
        }

        public void EndNeedlecasting(ConnectStatus connectStatus)
        {
            GiveNeedlecastEndingMessage(connectStatus);
            AC_Utils.DebugMessage("Ending needlecasting from " + Source + " to " + pawn.GetFullName());
            HediffSet_DirtyCache_Patch.looking = true;
			AlteredCarbonManager.Instance.suppressBodyChangeRegistration = true;
			try
			{
				UpdateSourcePawn(needlecastEnding: true);
				originalPawnData.OverwritePawn(pawn);
			}
			finally
			{
				AlteredCarbonManager.Instance.suppressBodyChangeRegistration = false;
			}
            var source = Source;
            pawn.ownership.UnclaimAll();
            TransferOwnership(pawnOwnership, pawn.ownership);
            pawnOwnership = null;

            if (source is Hediff_NeuralStack hediff)
            {
                var coma = hediff.pawn.GetHediff(AC_DefOf.AC_NeedlecastingStasis);
                hediff.needleCastingInto = null;
                hediff.pawn.health.RemoveHediff(coma);
                hediff.pawn.health.AddHediff(AC_DefOf.AC_NeedlecastingSickness);
                sourceHediff = null;
                hediff.pawn.ownership.UnclaimAll();
                TransferOwnership(sourceOwnership, hediff.pawn.ownership);
                sourceOwnership = null;
            }
            else if (source is NeuralStack stack)
            {
                stack.needleCastingInto = null;
                sourceStack = null;
                stack.NeuralData.hostPawn = null;
            }

            originalPawnData = null;
            sleeveRoles = null;
            if (wasEmptySleeve)
            {
                pawn.MakeEmptySleeve();
            }
            else
            {
                pawn.health.AddHediff(AC_DefOf.AC_NeedlecastingSickness);
            }
            HediffSet_DirtyCache_Patch.looking = false;
            // A waiting edit would otherwise undo everything that happened during the needlecast.
            source.NeuralData.RefreshEditedData();
        }

        public void GiveNeedlecastEndingMessage(ConnectStatus connectStatus)
        {
            if (connectStatus == ConnectStatus.StoppedManually)
            {
                Messages.Message("AC.PawnNoLongerNeedlecasting".Translate(Source.NeuralData.name.ToStringShort),
                    Source.ThingHolder, MessageTypeDefOf.NeutralEvent);
            }
            else
            {
                var cause = GetCause(connectStatus);
                if (cause != null)
                {
                    Messages.Message("AC.PawnStoppedNeedlecastingCause".Translate(Source.NeuralData.name.ToStringShort, cause),
                        Source.ThingHolder, MessageTypeDefOf.NegativeEvent);
                }
            }
        }

        public string GetCause(ConnectStatus connectStatus)
        {
            switch (connectStatus)
            {
                case ConnectStatus.LowConscioussness: return "AC.LowConscioussness".Translate();
                case ConnectStatus.TargetDead: return "AC.SleeveHasDied".Translate();
                case ConnectStatus.MatrixHasNoPower: return "AC.MatrixHasNoPower".Translate();
                case ConnectStatus.OutOfRange: return "AC.SleeveNoLongerReachable".Translate();
                case ConnectStatus.NoConnectedMatrix:
                    {
                        if (Source.ThingHolder is Pawn pawn)
                        {
                            return "AC.WasRemovedFromCryptoCasket".Translate(pawn);
                        }
                        return "AC.ConnectionDistrupted".Translate();
                    }
                case ConnectStatus.Lost: return "AC.ControlledSleeveLost".Translate();
                case ConnectStatus.SwitchedFaction: return "AC.NoLongerPartOfPlayerFaction".Translate(Faction.OfPlayer.name);
                case ConnectStatus.ConnectionDisrupted: return "AC.ConnectionDistrupted".Translate();
                case ConnectStatus.CasterDead: return "AC.CasterHasDied".Translate();
                case ConnectStatus.StackDestroyed: return "AC.CasterStackDestroyed".Translate();
            }
            return null;
        }

        public override void Tick()
        {
            base.Tick();
            if (pawn.IsHashIntervalTick(30))
            {
                if (Needlecasted)
                {
                    var connectStatus = GetConnectStatus(Source);
                    if (connectStatus != ConnectStatus.Connectable)
                    {
                        EndNeedlecasting(connectStatus);
                    }
                    else
                    {
                        UpdateSourcePawn(needlecastEnding: false);
                    }
                }
            }
        }

        public Building_NeuralMatrix GetSourceMatrix()
        {
            if (Source is Hediff_NeuralStack hediff && hediff.pawn.ParentHolder is Building_CryptosleepCasket casket)
            {
                return casket.GetConnectedMatrix(checkForPower: false);
            }
            else if (Source is NeuralStack stack && stack.ParentHolder is CompNeuralCache compCache)
            {
                return compCache.parent.GetConnectedMatrix(checkForPower: false);
            }
            return null;
        }

        private void UpdateSourcePawn(bool needlecastEnding)
        {
            var source = Source;
            if (source is Hediff_NeuralStack hediff)
            {
                hediff.NeuralData.CopyFromPawn(pawn, hediff.SourceStack);
                // Before restoring the source pawn, which can't take over a single role while the sleeve still has it.
                if (needlecastEnding)
                {
                    RemoveGainedRoles();
                }
                hediff.NeuralData.OverwritePawn(hediff.pawn, changeGlobalData: needlecastEnding);
            }
            else if (source is NeuralStack stack)
            {
                stack.NeuralData.CopyFromPawn(pawn, stack.def);
                if (needlecastEnding)
                {
                    RemoveGainedRoles();
                }
            }
        }

        // Roles the sleeve got during the needlecast belong to the needlecasting mind. They're removed directly, since
        // unassigning them normally would give the pawn a thought about losing the role.
        private void RemoveGainedRoles()
        {
            // Not stored for needlecasts started before the roles were tracked.
            if (sleeveRoles == null)
            {
                return;
            }
            var gainedRoles = GetAssignedRoles().Where(x => sleeveRoles.Contains(x) is false).ToList();
            if (gainedRoles.Count == 0)
            {
                return;
            }
            foreach (var role in gainedRoles)
            {
                if (role is Precept_RoleSingle single)
                {
                    single.chosenPawn = new IdeoRoleInstance(single);
                }
                else if (role is Precept_RoleMulti multi)
                {
                    multi.chosenPawns.RemoveAll(x => x.pawn == pawn);
                }
                // The same as in vanilla when the leader role is unassigned. If the sleeve's own mind was the leader,
                // restoring it makes it the leader again.
                if (role.def.leaderRole && Faction.OfPlayer.leader == pawn)
                {
                    Faction.OfPlayer.leader = null;
                }
            }
            pawn.abilities?.Notify_TemporaryAbilitiesChanged();
            pawn.Notify_DisabledWorkTypesChanged();
            pawn.apparel?.Notify_RoleChanged();
        }

        // Checks every ideoligion, since the needlecasting mind can follow a different one than the sleeve.
        private List<Precept_Role> GetAssignedRoles()
        {
            return Find.IdeoManager.IdeosListForReading.SelectMany(static x => x.RolesListForReading)
                .Where(x => x.IsAssigned(pawn)).ToList();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            if (Needlecasted)
            {
                yield return new Command_Action
                {
                    defaultLabel = "AC.EndNeedlecasting".Translate(),
                    defaultDesc = "AC.EndNeedlecastingDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Gizmos/EndNeedlecasting"),
                    action = delegate
                    {
                        var matrix = GetSourceMatrix();
                        if (matrix.Tile != pawn.Tile)
                        {
                            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("AC.NeedlecastingDisconnectWarning".Translate(pawn), delegate
                            {
                                EndNeedlecasting_UI();
                            }));
                        }
                        else
                        {
                            EndNeedlecasting_UI();
                        }
                    }
                };
            }
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (Needlecasted)
            {
                Source.NeuralData.AppendDebugData(sb, pawn);
            }
            return sb.ToString().TrimEndNewlines();
        }

        private void EndNeedlecasting_UI()
        {
            AlteredCarbonManager.Instance.actionsToDo.Add((Time.frameCount + 1, delegate
            {
                EndNeedlecasting(ConnectStatus.StoppedManually);
            }));
        }
    }
}