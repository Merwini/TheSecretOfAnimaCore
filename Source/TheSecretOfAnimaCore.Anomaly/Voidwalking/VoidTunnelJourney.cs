using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace tsoa.core.anomaly;

// Owned by the travelling caravan or its ambush site, never both in a save.
public class VoidTunnelJourney : IExposable
{
    public WorldObject_VoidTunnelExit tunnel;
    public PlanetTile entranceTile;
    public PlanetTile exitTile;
    public bool towardExit;
    public double position;
    public int ambushesExperienced;
    public int ambushGracePeriodTicks;
    public string caravanName;

    private float distance;

    public VoidTunnelJourney()
    {
    }

    public VoidTunnelJourney(WorldObject_VoidTunnelExit tunnel, bool towardExit)
    {
        this.tunnel = tunnel;
        entranceTile = tunnel.Entrance.Map.Tile;
        exitTile = tunnel.Tile;
        this.towardExit = towardExit;
        position = towardExit ? 0f : 1f;
    }

    public bool Open => tunnel?.Entrance?.HasOpenTunnel(tunnel) == true && entranceTile == tunnel.Entrance.Map.Tile && exitTile == tunnel.Tile;
    public bool Arrived => towardExit ? position >= 1f : position <= 0f;
    public PlanetTile Origin => towardExit ? entranceTile : exitTile;
    public PlanetTile Destination => towardExit ? exitTile : entranceTile;
    public Vector3 DrawPos => Vector3.Slerp(Find.WorldGrid.GetTileCenter(entranceTile), Find.WorldGrid.GetTileCenter(exitTile), (float)position);

    public float Distance
    {
        get
        {
            if (distance <= 0f)
            {
                distance = Mathf.Max(1f, Find.WorldGrid.ApproxDistanceInTiles(entranceTile, exitTile));
            }
            return distance;
        }
    }

    public float Remaining => Distance * (float)(towardExit ? 1f - position : position);

    public void Advance(float tiles)
    {
        float step = tiles / Distance;
        position = towardExit ? System.Math.Min(1f, position + step) : System.Math.Max(0f, position - step);
    }

    public void ExposeData()
    {
        Scribe_References.Look(ref tunnel, "tunnel");
        Scribe_Values.Look(ref entranceTile, "entranceTile", PlanetTile.Invalid);
        Scribe_Values.Look(ref exitTile, "exitTile", PlanetTile.Invalid);
        Scribe_Values.Look(ref towardExit, "towardExit");
        Scribe_Values.Look(ref position, "position");
        Scribe_Values.Look(ref ambushesExperienced, "ambushesExperienced");
        Scribe_Values.Look(ref ambushGracePeriodTicks, "cooldownTicks");
        Scribe_Values.Look(ref caravanName, "caravanName");
    }
}
