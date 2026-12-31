using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace tsoa.core.anomaly;

public partial class WorldObject_VoidTunnelCaravan : Caravan
{
    private int nextSpeedCheck;
    private int nextArrivalAttempt;
    private float tilesPerTick;

    private VoidTunnelJourney journey;
    public VoidTunnelJourney Journey => journey;
    public override Vector3 DrawPos => journey?.DrawPos ?? base.DrawPos;
    // public override bool ExpandingIconFlipHorizontal => journey != null &&
    //     GenWorldUI.WorldToUIPosition(Find.WorldGrid.GetTileCenter(journey.Origin)).x >
    //     GenWorldUI.WorldToUIPosition(Find.WorldGrid.GetTileCenter(journey.Destination)).x;

    internal bool MovingThroughTunnel => Spawned && journey != null && !journey.Arrived && !ambushQueued && !CantMove;

    // Void caravans don't use pather. And, like drop pods, do not actually move from tile to tile, so can't use WouldBeRestingAt()
    internal bool NightRestingInTunnel
    {
        get
        {
            if (!Spawned || journey == null || !needs.AnyPawnsNeedRest)
                return false;

            Vector3 pos = DrawPos;
            float hour = GenDate.HourFloat(GenTicks.TicksAbs, Mathf.Atan2(pos.x, -pos.z) * Mathf.Rad2Deg);
            return hour < CaravanNightRestUtility.WakeUpHour || hour > CaravanNightRestUtility.RestStartHour;
        }
    }

    private float TilesPerTick
    {
        get
        {
            if (GenTicks.TicksGame >= nextSpeedCheck)
            {
                tilesPerTick = VoidGateUtility.SpeedMultiplier / (float)Math.Max(1, TicksPerMove);
                nextSpeedCheck = GenTicks.TicksGame + 60;
            }
            return tilesPerTick;
        }
    }

    // Mostly based on CaravanMaker.MakeCaravan()
    private static WorldObject_VoidTunnelCaravan Create(VoidTunnelJourney journey)
    {
        var voidCaravan = (WorldObject_VoidTunnelCaravan)WorldObjectMaker.MakeWorldObject(Anomaly_MiscDefOf.TSOA_VoidTunnelCaravan);
        voidCaravan.journey = journey;
        voidCaravan.Tile = journey.Origin;
        voidCaravan.SetFaction(Faction.OfPlayer);
        Find.WorldObjects.Add(voidCaravan);
        voidCaravan.Name = journey.caravanName;
        voidCaravan.SetUniqueId(Find.UniqueIDsManager.GetNextCaravanID());
        return voidCaravan;
    }

    // used when pawns are leaving map through a void gate, or when reforming after an ambush
    internal static WorldObject_VoidTunnelCaravan DepartMap(List<Pawn> pawns, VoidTunnelJourney journey)
    {
        WorldObject_VoidTunnelCaravan voidCaravan = Create(journey);
        foreach (Pawn pawn in pawns.OrderBy(p => p.CarriedBy != null))
        {
            if (!voidCaravan.ContainsPawn(pawn))
            {
                voidCaravan.AddPawn(pawn, addCarriedPawnToWorldPawnsIfAny: false);
            }
        }
        foreach (Pawn pawn in voidCaravan.PawnsListForReading.ToList())
        {
            if (!pawn.IsWorldPawn())
            {
                pawn.ExitMap(allowedToJoinOrCreateCaravan: false, Rot4.Invalid);
            }
        }

        voidCaravan.Name ??= CaravanNameGenerator.GenerateCaravanName(voidCaravan);
        return voidCaravan;
    }

    // used when an existing caravan enters a void tunnel exit
    internal static bool EnterTunnel(Caravan normalCaravan, WorldObject_VoidTunnelExit exit)
    {
        WorldObject_VoidTunnelCaravan voidCaravan = Create(new VoidTunnelJourney(exit, false) { caravanName = normalCaravan.Name });
        normalCaravan.pawns.TryTransferAllToContainer(voidCaravan.pawns, canMergeWithExistingStacks: false);
        if (normalCaravan.pawns.Count != 0)
        {
            voidCaravan.pawns.TryTransferAllToContainer(normalCaravan.pawns, canMergeWithExistingStacks: false);
            voidCaravan.Destroy();
            return false;
        }
        normalCaravan.Destroy();
        CameraJumper.TryJumpAndSelect(voidCaravan);
        return true;
    }

    public override void TickInterval(int delta)
    {
        if (!Spawned)
            return;

        if (journey?.Open != true)
        {
            LoseExpedition();
            return;
        }

        // Let the normal caravan trackers handle food, medicine, beds, carried members and drugs
        base.TickInterval(delta);

        if (!Spawned || ambushQueued)
            return;

        if (MovingThroughTunnel)
        {
            journey.Advance(delta * TilesPerTick);
        }
        if (journey.Arrived)
        {
            TryArrive();
        }
        else
        {
            CheckIfAmbush(delta);
        }
    }

    private void TryArrive()
    {
        if (GenTicks.TicksGame < nextArrivalAttempt)
            return;

        nextArrivalAttempt = GenTicks.TicksGame + 60;
        if (journey.towardExit)
        {
            Caravan normalCaravan = CaravanMaker.MakeCaravan(Array.Empty<Pawn>(), Faction, journey.exitTile, true);
            pawns.TryTransferAllToContainer(normalCaravan.pawns, canMergeWithExistingStacks: false);
            if (pawns.Count != 0)
            {
                normalCaravan.pawns.TryTransferAllToContainer(pawns, canMergeWithExistingStacks: false);
                normalCaravan.Destroy();
                return;
            }
            normalCaravan.Name = Name;
            if (Find.WorldSelector.IsSelected(this))
            {
                CameraJumper.TryJumpAndSelect(normalCaravan);
            }
            Destroy();
            Messages.Message("TSOA_VoidGateCaravanEmerged".Translate(normalCaravan.Label), normalCaravan, MessageTypeDefOf.TaskCompletion);
            return;
        }

        Building_VoidGateEntrance gate = journey.tunnel.Entrance;
        List<IntVec3> cells = VoidGateUtility.ArrivalCells(gate.Map, gate.InteractionCell, pawns.Count);

        if (cells == null)
            return;

        int index = 0;
        CaravanEnterMapUtility.Enter(this, gate.Map, _ => cells[index++], CaravanDropInventoryMode.UnloadIndividually);
        Messages.Message("TSOA_VoidGateCaravanEmerged".Translate(Label), gate, MessageTypeDefOf.TaskCompletion);
    }

    public override void Notify_MemberDied(Pawn member)
    {
        // Vanilla clears the caravan when its last owner dies and only notifies the cargo.
        List<Pawn> survivors = PawnsListForReading.Where(p => p != member).ToList();
        base.Notify_MemberDied(member);
        if (!Destroyed)
            return;

        foreach (Pawn pawn in survivors)
        {
            NotifyMemberLost(pawn);
        }
    }

    private void NotifyMemberLost(Pawn pawn)
    {
        pawn.inventory.UnloadEverything = false;
        // CompOverseerSubject removes the overseer relation and releases the mech's bandwidth.
        pawn.Notify_AbandonedAtTile(Tile);
    }

    internal void LoseExpedition()
    {
        if (Destroyed)
            return;

        foreach (Pawn pawn in PawnsListForReading.ToList())
        {
            RemovePawn(pawn);
            Find.Storyteller.Notify_PawnEvent(pawn, AdaptationEvent.LostBecauseMapClosed);
            PawnDiedOrDownedThoughtsUtility.TryGiveThoughts(pawn, null, PawnDiedOrDownedThoughtsKind.Lost);
            pawn.ownership?.UnclaimAll();
            pawn.guest?.SetGuestStatus(null);
            NotifyMemberLost(pawn);
        }
        Destroy();
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        if (journey != null && !ambushQueued)
        {
            yield return new Command_Action
            {
                defaultLabel = "TSOA_VoidGateTurnBack".Translate(),
                defaultDesc = "TSOA_VoidGateTurnBackDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan"),
                action = () => journey.towardExit = !journey.towardExit
            };

            if (DebugSettings.godMode && !journey.Arrived)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Force ambush",
                    defaultDesc = "Ambush this caravan immediately",
                    icon = TexCommand.Attack,
                    action = QueueAmbush
                };
            }
        }
    }

    public override IEnumerable<FloatMenuOption> GetTransportersFloatMenuOptions(IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction) => Enumerable.Empty<FloatMenuOption>();

    public override string GetInspectString()
    {
        if (journey?.Open != true)
            return "TSOA_VoidGateEntranceMissing".Translate();
            
        string status = journey.Arrived ? "TSOA_VoidGateCaravanWaitingToUnload".Translate() :
            AllOwnersDowned ? "AllCaravanMembersDowned".Translate() :
            AllOwnersHaveMentalBreak ? "AllCaravanMembersMentalBreak".Translate() :
            ImmobilizedByMass ? "CaravanImmobilizedByMass".Translate() :
            NightResting ? "TSOA_VoidGateCaravanResting".Translate() :
            "TSOA_VoidGateCaravanTraveling".Translate((1f - journey.Remaining / journey.Distance).ToStringPercent());

        string target = journey.towardExit ? journey.tunnel.LabelCap : journey.tunnel.Entrance.Map.Parent.LabelCap;

        float nutrition = CaravanInventoryUtility.AllInventoryItems(this).Where(t => t.def.IsNutritionGivingIngestible).Sum(t => t.GetStatValue(StatDefOf.Nutrition) * t.stackCount);
        float speed = TilesPerTick * GenDate.TicksPerDay;

        return status + "\n" + "TSOA_VoidGateRoute".Translate(target, journey.Remaining.ToString("0.#"),
            speed.ToString("0.#"), (journey.Remaining / speed).ToString("0.##")) + "\n" +
            "TSOA_VoidGateMass".Translate(MassUsage.ToString("0.#"), MassCapacity.ToString("0.#")) + "  " +
            "TSOA_VoidGateFood".Translate(nutrition.ToString("0.#")) + "\n" + journey.tunnel.DangerReport;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref journey, "journey");
    }
}
