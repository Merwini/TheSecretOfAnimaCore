using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace tsoa.core.anomaly;

public abstract class Building_VoidGateEndpoint : Building
{
    public enum GateMode { Closed, VoidDivePrepared, VoidDiveStarted, VoidTunnelPrepared, VoidTunnelOpen }

    protected GateMode gateMode;
    private Building_VoidGateEndpoint partnerGate;
    protected bool TransferQueued { get; private set; }
    public virtual bool IsGateOpen => false;
    public Building_VoidGateEndpoint PartnerGate { get => partnerGate; set => partnerGate = value; }
    public Map DestinationMap => partnerGate?.Map;
    protected abstract string LoadLabelKey { get; }
    protected virtual string LoadDescKey => "TSOA_VoidGateLoadDesc";

    private Lord Expedition => Map?.lordManager.lords.FirstOrDefault(l => l.LordJob is LordJob_FormVoidExpedition job && job.Gate == this);

    protected abstract string DepartureBlockReason();
    protected abstract bool TryDepart(List<Pawn> pawns, out string reason);

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var g in base.GetGizmos())
            yield return g;

        Lord lord = Expedition;
        if (lord != null)
        {
            yield return new Command_Action
            {
                defaultLabel = "CommandCancelFormingCaravan".Translate(),
                defaultDesc = "CommandCancelFormingCaravanDesc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = CancelFormation
            };
            yield break;
        }

        Command_Action formCaravan = new()
        {
            defaultLabel = LoadLabelKey.Translate(),
            defaultDesc = LoadDescKey.Translate(),
            icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/FormCaravan"),
            action = () => Find.WindowStack.Add(new Dialog_FormVoidExpedition(this))
        };
        string reason = TransferQueued ? "TSOA_VoidGateAlreadyLoading".Translate().ToString() : DepartureBlockReason();
        if (reason != null)
        {
            formCaravan.Disable(reason);
        }
        yield return formCaravan;
    }

    internal void CancelFormation()
    {
        if (Expedition is Lord lord)
        {
            CaravanFormingUtility.StopFormingCaravan(lord);
        }
    }

    internal string CheckForPawnBlockingReason(List<Pawn> pawns)
    {
        if (!Spawned || !InteractionCell.Standable(Map))
            return "TSOA_VoidGateBlocked".Translate();

        string reason = DepartureBlockReason();
        if (reason != null)
            return reason;
        if (!pawns.Any(VoidGateUtility.CanLead))
            return "TSOA_VoidGateNeedsColonist".Translate();

        foreach (Pawn pawn in pawns)
        {
            if (pawn.MapHeld != Map || pawn.Dead || pawn.InMentalState)
                return "TSOA_VoidGateUnavailable".Translate(pawn.LabelShortCap);
            if (!pawn.Spawned)
            {
                if (pawn.Downed && pawn.CarriedBy is Pawn carrier && pawns.Contains(carrier))
                    continue;
                return "TSOA_VoidGateUnavailable".Translate(pawn.LabelShortCap);
            }
            if (pawn.Downed)
            {
                if (!JobGiver_PrepareCaravan_GatherDownedPawns.IsDownedPawnNearExitPoint(pawn, InteractionCell)
                    && !pawns.Any(p => VoidGateUtility.CanLead(p) 
                    && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                    && p.CanReach(pawn, PathEndMode.Touch, Danger.Deadly)))
                    return "TSOA_VoidGateUnavailable".Translate(pawn.LabelShortCap);
                continue;
            }
            bool reachable = AnimalPenUtility.NeedsToBeManagedByRope(pawn)
                ? pawns.Any(p => VoidGateUtility.CanLead(p) && GatherAnimalsAndSlavesForCaravanUtility.CanRoperTakeAnimalToDest(p, pawn, InteractionCell))
                : pawn.CanReach(InteractionCell, PathEndMode.OnCell, Danger.Deadly);
            if (!reachable)
                return "TSOA_VoidGateUnavailable".Translate(pawn.LabelShortCap);
        }
        return null;
    }

    internal void QueueDeparture(List<Pawn> pawns)
    {
        if (TransferQueued)
            return;

        TransferQueued = true;
        LongEventHandler.QueueLongEvent(() =>
        {
            try
            {
                string reason = CheckForPawnBlockingReason(pawns);
                if (reason == null && pawns.Any(p => !p.PositionHeld.InHorDistOf(InteractionCell, 10f) || (p.carryTracker?.CarriedThing is Pawn passenger && !pawns.Contains(passenger))))
                {
                    reason = "TSOA_VoidGateGatherFailed".Translate();
                }
                if (reason == null && CollectionsMassCalculator.MassUsage(pawns, IgnorePawnsInventoryMode.DontIgnore) > CollectionsMassCalculator.Capacity(pawns))
                {
                    reason = "TooBigCaravanMassUsage".Translate();
                }
                if (reason != null || !TryDepart(pawns, out reason))
                {
                    if (Map?.IsPlayerHome == true)
                    {
                        foreach (Pawn pawn in pawns.Where(p => p.Map == Map))
                        {
                            pawn.inventory.UnloadEverything = true;
                        }
                    }
                    Messages.Message(reason, this, MessageTypeDefOf.RejectInput);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[TSOA] Void gate departure failed: {ex}");
                Messages.Message("TSOA_VoidGateTransferFailed".Translate(), this, MessageTypeDefOf.RejectInput);
            }
            finally
            {
                TransferQueued = false;
            }
        }, "GeneratingMap", false, null);
    }

    protected static bool CrossGate(List<Pawn> pawns, Building_VoidGateEndpoint destination)
    {
        Map map = destination.Map;
        List<IntVec3> cells = VoidGateUtility.ArrivalCells(map, destination.InteractionCell, pawns.Count);
        if (cells == null)
            return false;

        foreach (Pawn carriedPawn in pawns)
        {
            carriedPawn.CarriedBy?.carryTracker.innerContainer.Remove(carriedPawn);
        }
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            pawn.jobs?.StopAll();
            pawn.roping?.BreakAllRopes();
            if (pawn.Spawned)
            {
                pawn.DeSpawn();
            }
            GenSpawn.Spawn(pawn, cells[i], map, Rot4.Random);
            pawn.inventory.UnloadEverything = map.IsPlayerHome;
            if (map.IsPlayerHome && pawn.IsPrisoner)
            {
                pawn.guest.WaitInsteadOfEscapingForDefaultTicks();
            }
        }
        if (map.IsPlayerHome)
        {
            CaravanFormingUtility.LeadAnimalsToPen(pawns);
        }
        Current.Game.CurrentMap = map;
        CameraJumper.TryJump(destination);
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref partnerGate, "partnerGate");
    }
}
