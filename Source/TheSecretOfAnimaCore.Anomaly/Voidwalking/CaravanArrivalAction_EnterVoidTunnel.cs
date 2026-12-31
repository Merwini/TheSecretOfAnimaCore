using Verse;
using RimWorld;
using RimWorld.Planet;

namespace tsoa.core.anomaly;


public class CaravanArrivalAction_EnterVoidTunnel : CaravanArrivalAction
{
    private WorldObject_VoidTunnelExit tunnelExit;

    private string ColonyName => tunnelExit?.Entrance?.Map?.Parent?.Label ?? tunnelExit?.Label ?? string.Empty;

    public override string Label => "TSOA_VoidGateTunnelTo".Translate(ColonyName);
    public override string ReportString => "TSOA_VoidGateTunnelReport".Translate(ColonyName);

    public CaravanArrivalAction_EnterVoidTunnel()
    {
    }

    public CaravanArrivalAction_EnterVoidTunnel(WorldObject_VoidTunnelExit tunnelExit)
    {
        this.tunnelExit = tunnelExit;
    }

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(caravan, destinationTile);
        if (!report)
            return report;

        if (tunnelExit == null || tunnelExit.Tile != destinationTile)
            return false;

        return CanEnter(caravan, tunnelExit);
    }

    public override void Arrived(Caravan caravan) => tunnelExit?.SendCaravan(caravan);

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref tunnelExit, "tunnelExit");
    }

    public static FloatMenuAcceptanceReport CanEnter(Caravan caravan, WorldObject_VoidTunnelExit tunnelExit)
    {
        if (caravan is WorldObject_VoidTunnelCaravan || tunnelExit?.Entrance?.HasOpenTunnel(tunnelExit) != true)
            return FloatMenuAcceptanceReport.WithFailReason("TSOA_VoidGateEntranceMissing".Translate());

        if (caravan.Shuttle != null)
            return FloatMenuAcceptanceReport.WithFailReason("TSOA_VoidGateNoShuttles".Translate());

        if (!caravan.PawnsListForReading.Any(VoidGateUtility.CanLead))
            return FloatMenuAcceptanceReport.WithFailReason("TSOA_VoidGateNeedsColonist".Translate());
            
        if (caravan.ImmobilizedByMass)
            return FloatMenuAcceptanceReport.WithFailReason("CaravanImmobilizedByMass".Translate());

        return true;
    }
}
