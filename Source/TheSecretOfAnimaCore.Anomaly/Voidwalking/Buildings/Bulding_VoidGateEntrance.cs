using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace tsoa.core.anomaly;

public class Building_VoidGateEntrance : Building_VoidGateEndpoint, IThingGlower
{
    private WorldObject_VoidTunnelExit tunnelExit;
    public WorldObject_VoidTunnelExit TunnelExit => tunnelExit;
    // TODO use ritual quality to space out entities emerging from the open gate
    private float ritualQuality;

    internal float RitualQuality => ritualQuality;
    public override bool IsGateOpen => gateMode != GateMode.Closed;
    protected override string LoadLabelKey => "TSOA_VoidGateLoadGate";
    protected override string LoadDescKey => gateMode == GateMode.VoidTunnelOpen ? "TSOA_VoidGateTunnelDesc" : base.LoadDescKey;
    public bool ShouldBeLitNow() => IsGateOpen;

    internal bool HasOpenTunnel(WorldObject_VoidTunnelExit exit) => Spawned && gateMode == GateMode.VoidTunnelOpen
        && Map.Parent != null && Map.Tile.Valid && exit != null && exit.Spawned && exit.Entrance == this && exit == tunnelExit
        && exit.Tile.Valid && exit.Tile.Layer == Map.Tile.Layer && exit.Tile.LayerDef.canFormCaravans;

    public void PrepareVoidDive(float ritualQuality) =>
        PrepareGate(GateMode.VoidDivePrepared, ritualQuality, "TSOA_VoidGateDivePrepared");

    public void PrepareVoidTunnel(float ritualQuality) =>
        PrepareGate(GateMode.VoidTunnelPrepared, ritualQuality, "TSOA_VoidGateTunnelPrepared");

    private void PrepareGate(GateMode mode, float ritualQuality, string messageKey)
    {
        if (IsGateOpen)
            return;

        Map.designationManager.TryRemoveDesignationOn(this, DesignationDefOf.Deconstruct);
        this.ritualQuality = ritualQuality;
        gateMode = mode;
        Messages.Message(messageKey.Translate(), this, MessageTypeDefOf.PositiveEvent);
    }

    protected override string DepartureBlockReason()
    {
        switch (gateMode)
        {
            case GateMode.VoidDivePrepared:
                return null;
            case GateMode.VoidTunnelOpen when HasOpenTunnel(tunnelExit):
                return null;
            case GateMode.VoidDiveStarted:
                return "TSOA_VoidGateExpeditionAway".Translate();
            case GateMode.VoidTunnelPrepared:
            case GateMode.VoidTunnelOpen:
                return "TSOA_VoidGateTunnelExitNotSpawned".Translate();
            default:
                return "TSOA_VoidGateClosed".Translate();
        }
    }

    protected override bool TryDepart(List<Pawn> pawns, out string reason)
    {
        if (gateMode == GateMode.VoidTunnelOpen)
        {
            reason = "TSOA_VoidGateTunnelDepartureFailed".Translate();
            if (VoidGateUtility.HasShuttle(pawns))
                return false;
            var voidCaravan = WorldObject_VoidTunnelCaravan.DepartMap(pawns, new VoidTunnelJourney(tunnelExit, true));
            Messages.Message("MessageFormedCaravan".Translate(voidCaravan.Name).CapitalizeFirst(), voidCaravan, MessageTypeDefOf.TaskCompletion);
            return true;
        }

        reason = "TSOA_VoidGateGenerationFailed".Translate();
        // TODO different void dive maps
        Map diveMap = PocketMapUtility.GeneratePocketMap(new IntVec3(75, 1, 75), Anomaly_MiscDefOf.TSOA_VoidDive_Test, null, Map);
        Building_VoidGateExit exit = diveMap.listerThings.AllThings.OfType<Building_VoidGateExit>().FirstOrDefault();
        if (exit == null)
        {
            PocketMapUtility.DestroyPocketMap(diveMap);
            return false;
        }

        PartnerGate = exit;
        exit.PartnerGate = this;
        gateMode = GateMode.VoidDiveStarted;
        if (CrossGate(pawns, exit))
            return true;

        // Something went wrong with CrossGate(), rewind
        PartnerGate = null;
        gateMode = GateMode.VoidDivePrepared;
        PocketMapUtility.DestroyPocketMap(diveMap);
        return false;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var g in base.GetGizmos())
            yield return g;

        if (DebugSettings.godMode && !IsGateOpen)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: Prepare Void Dive (0% quality)",
                action = () => PrepareVoidDive(0f)
            };
            yield return new Command_Action
            {
                defaultLabel = "DEV: Prepare Void Dive (100% quality)",
                action = () => PrepareVoidDive(1f)
            };

            yield return new Command_Action
            {
                defaultLabel = "DEV: Prepare Void Tunnel (0% quality)",
                action = () => PrepareVoidTunnel(0f)
            };
            yield return new Command_Action
            {
                defaultLabel = "DEV: Prepare Void Tunnel (100% quality)",
                action = () => PrepareVoidTunnel(1f)
            };
        }

        if (gateMode == GateMode.VoidTunnelPrepared && TunnelExit == null)
        {
            yield return new Command_Action
            {
                defaultLabel = "TSOA_VoidGateSelectTunnelExit".Translate(),
                defaultDesc = "TSOA_VoidGateSelectTunnelExitDesc".Translate(),
                icon = def.uiIcon,
                action = BeginTunnelExitTargeting
            };
        }

        if (IsGateOpen)
        {
            Command_Action close = new()
            {
                defaultLabel = "TSOA_VoidGateClose".Translate(),
                defaultDesc = "TSOA_VoidGateCloseDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                action = RequestClose
            };

            if (TransferQueued)
            {
                close.Disable("TSOA_VoidGateAlreadyLoading".Translate());
            }
            yield return close;
        }
    }

    private void BeginTunnelExitTargeting()
    {
        if (!Spawned || gateMode != GateMode.VoidTunnelPrepared || TunnelExit != null)
            return;

        CameraJumper.TryJump(CameraJumper.GetWorldTarget(new GlobalTargetInfo(Map.Tile)));
        Find.WorldSelector.ClearSelection();
        Find.WorldTargeter.BeginTargeting(
            TryPlaceTunnelExit,
            canTargetTiles: true,
            mouseAttachment: def.uiIcon,
            closeWorldTabWhenFinished: true,
            onUpdate: () =>
            {
                if (!Spawned || gateMode != GateMode.VoidTunnelPrepared || TunnelExit != null)
                {
                    Find.WorldTargeter.StopTargeting();
                }
            },
            extraLabelGetter: target => CanPlaceTunnelExit(target.Tile, out string reason) ? "TSOA_VoidGateChooseTunnelExit".Translate() : reason);
    }

    private bool CanPlaceTunnelExit(PlanetTile tile, out string failureReason)
    {
        failureReason = null;

        if (!tile.Valid)
        {
            failureReason = "TSOA_VoidGateTunnelInvalidTile".Translate();
            return false;
        }
        if (!Map.Tile.Valid || tile.Layer != Map.Tile.Layer || !tile.LayerDef.canFormCaravans)
        {
            failureReason = "TSOA_VoidGateTunnelWrongLayer".Translate();
            return false;
        }
        if (Find.World.Impassable(tile))
        {
            failureReason = "TSOA_VoidGateTunnelImpassable".Translate();
            return false;
        }

        List<PlanetTile> neighbors = new();
        Find.WorldGrid.GetTileNeighbors(tile, neighbors);
        if (!neighbors.Any(neighbor => !Find.World.Impassable(neighbor)))
        {
            failureReason = "TSOA_VoidGateTunnelNoPassableNeighbor".Translate();
            return false;
        }
        if (Find.WorldObjects.AnyWorldObjectAt(tile) || neighbors.Any(neighbor => Find.WorldObjects.AnyWorldObjectAt(neighbor)))
        {
            failureReason = "TSOA_VoidGateTunnelWorldObjectNearby".Translate();
            return false;
        }
        return true;
    }

    private bool TryPlaceTunnelExit(GlobalTargetInfo target)
    {
        // Check in case something happened to the Entrance while targeting
        if (!Spawned || gateMode != GateMode.VoidTunnelPrepared || TunnelExit != null)
            return true;

        if (!CanPlaceTunnelExit(target.Tile, out string reason))
        {
            Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
            return false;
        }

        WorldObject_VoidTunnelExit exit = (WorldObject_VoidTunnelExit)WorldObjectMaker.MakeWorldObject(Anomaly_MiscDefOf.TSOA_VoidTunnelExit);
        exit.Tile = target.Tile;
        exit.SetFaction(Faction.OfPlayer);
        exit.Entrance = this;
        Find.WorldObjects.Add(exit);
        tunnelExit = exit;
        gateMode = GateMode.VoidTunnelOpen;
        Messages.Message("TSOA_VoidGateTunnelOpened".Translate(), exit, MessageTypeDefOf.PositiveEvent);
        return true;
    }

    private void RequestClose()
    {
        if (DestinationMap?.mapPawns.AllPawns.Count > 0 || tunnelExit?.HasExpeditions == true)
        {
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("TSOA_VoidGateCloseWarning".Translate(), CloseGate, destructive: true));
        }
        else
        {
            CloseGate();
        }
    }

    public void CloseGate()
    {
        CancelFormation();
        Map oldMap = DestinationMap;
        PartnerGate?.CancelFormation();
        PartnerGate = null;
        gateMode = GateMode.Closed;
        if (tunnelExit != null && !tunnelExit.Destroyed)
        {
            tunnelExit.Destroy();
        }
        tunnelExit = null;
        ritualQuality = 0f;
        if (oldMap != null)
        {
            if (Find.CurrentMap == oldMap && Spawned)
            {
                Current.Game.CurrentMap = Map;
            }
            PocketMapUtility.DestroyPocketMap(oldMap);
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        CloseGate();
        base.DeSpawn(mode);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        CloseGate();
        base.Destroy(mode);
    }

    public override AcceptanceReport DeconstructibleBy(Faction faction)
    {
        if (IsGateOpen)
            return "TSOA_VoidGateCloseBeforeDeconstruct".Translate();

        return base.DeconstructibleBy(faction);
    }

    public override string GetInspectString()
    {
        string status = gateMode switch
        {
            GateMode.VoidTunnelPrepared => "TSOA_VoidGateTunnelExitNotSpawned",
            GateMode.VoidTunnelOpen => "TSOA_VoidGateTunnelReady",
            _ => !IsGateOpen ? "TSOA_VoidGateClosed" : DestinationMap == null ? "TSOA_VoidGateDiveReady" : "TSOA_VoidGateExpeditionAway"
        };
        StringBuilder sb = new(base.GetInspectString());
        sb.AppendLineIfNotEmpty();
        sb.Append(status.Translate());

        if (tunnelExit?.Spawned == true)
        {
            sb.AppendLine();
            sb.Append(tunnelExit.DangerReport);
        }

        return sb.ToString();;
    }

    public override void ExposeData()
    {
        base.ExposeData();

        Scribe_References.Look(ref tunnelExit, "tunnelExit");
        Scribe_Values.Look(ref gateMode, "gateMode");
        Scribe_Values.Look(ref ritualQuality, "ritualQuality");
    }
}
