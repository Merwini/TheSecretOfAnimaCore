using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace tsoa.core.anomaly;

internal static class VoidGateUtility
{
    internal const float SpeedMultiplier = 4f;

    internal static bool CanLead(Pawn p) => p != null && !p.Dead && !p.Destroyed && !p.Downed && !p.InMentalState && CaravanUtility.IsOwner(p, Faction.OfPlayer);

    internal static bool HasShuttle(List<Pawn> pawns) => ModsConfig.OdysseyActive && pawns.Any(p => p.inventory.innerContainer.Any(t => t.GetInnerIfMinified() is Building_PassengerShuttle));

    internal static List<IntVec3> ArrivalCells(Map map, IntVec3 center, int count, float radius = 12f)
    {
        if (count == 0 || !center.InBounds(map) || !center.Standable(map))
            return null;

        List<IntVec3> cells = new(count);
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true))
        {
            if (cell.InBounds(map) && cell.Standable(map) && cell.GetFirstPawn(map) == null && map.reachability.CanReach(center, cell, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
            {
                cells.Add(cell);
                if (cells.Count == count)
                    return cells;
            }
        }
        return null;
    }

    internal static Building_VoidGateEntrance GateBlockingLaunch(Building_GravEngine engine)
    {
        if (engine.Map is not Map map)
            return null;

        foreach (Thing thing in map.listerThings.ThingsOfDef(Anomaly_ThingDefOf.TSOA_VoidGate))
        {
            if (thing is Building_VoidGateEntrance { IsGateOpen: true } gate && (!map.listerThings.AnyThingWithDef(ThingDefOf.GravAnchor) || engine.OnValidSubstructure(gate)))
                return gate;
        }
        return null;
    }
}
