using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace tsoa.core.anomaly;

public class WorldObject_VoidTunnelAmbush : PocketMapParent
{
    internal bool Flanked;
    internal IntVec3 EndOffset;

    internal VoidTunnelJourney Journey;
    public override bool UseGenericEnterMapFloatMenuOption => false;
    public override AcceptanceReport CanBeSettled => false;

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var g in base.GetGizmos())
            yield return g;

        if (Journey == null || Map == null)
            yield break;

        string reason = GetReformBlockingReason();

        yield return ReformCommand(reason);
    }

    private Command_Action ReformCommand(string reason)
    {
        Command_Action command = new()
        {
            defaultLabel = "TSOA_VoidGateCaravanReform".Translate(),
            defaultDesc = "TSOA_VoidGateCaravanReformDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan"),
            action = () => Find.WindowStack.Add(new Dialog_FormVoidExpedition(this))
        };

        if (reason != null)
        {
            command.Disable(reason);
        }

        return command;
    }

    internal string GetReformBlockingReason()
    {
        if (GenHostility.AnyHostileActiveThreatToPlayer(Map))
            return "TSOA_VoidGateCaravanAmbushHostiles".Translate();

        if (!Map.mapPawns.AllPawnsSpawned.Any(VoidGateUtility.CanLead))
            return "TSOA_VoidGateNeedsColonist".Translate();

        return null;
    }

    internal void Reform(List<Pawn> pawns)
    {
        WorldObject_VoidTunnelCaravan voidCaravan = WorldObject_VoidTunnelCaravan.DepartMap(pawns, Journey);
        Journey = null;
        Destroy();
        CameraJumper.TryJumpAndSelect(voidCaravan);
        Find.WorldCameraDriver.JumpTo(voidCaravan.DrawPos);
    }

    public override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (Spawned
            && (Journey?.Open != true
                || !HasMap
                || !Map.mapPawns.AllPawns.Any(p => !p.Dead && CaravanUtility.IsOwner(p, Faction))))
        {
            Destroy();
        }
    }

    public override void Destroy()
    {
        base.Destroy();
        // TODO letter or message, need to check if vanilla already does one
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref Journey, "journey");
    }
}
