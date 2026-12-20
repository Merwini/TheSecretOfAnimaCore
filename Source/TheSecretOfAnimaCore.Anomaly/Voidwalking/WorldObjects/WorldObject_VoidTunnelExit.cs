using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace tsoa.core.anomaly;

public class WorldObject_VoidTunnelExit : WorldObject
{
    private Building_VoidGateEntrance entrance;
    public Building_VoidGateEntrance Entrance { get => entrance; set => entrance = value; }

    public float DaysOpen => (GenTicks.TicksGame - creationGameTicks) / (float)GenDate.TicksPerDay;
    public float Danger => CalculateDanger(entrance.RitualQuality, DaysOpen);
    internal static float CalculateDanger(float quality, float days) => (1f - Mathf.Clamp01(quality)) * 2.5f + days * 0.25f;
    public int DangerTier => Mathf.Clamp(Mathf.FloorToInt(Danger), 0, 5);
    public string DangerReport => "TSOA_VoidGateDanger".Translate(Danger.ToString("0.00"), DangerTier == 5 ? "TSOA_VoidGateUnlimited".Translate().ToString() : DangerTier.ToString());

    private IEnumerable<WorldObject> Expeditions => Find.WorldObjects.AllWorldObjects.Where(o =>
        (o is WorldObject_VoidTunnelCaravan voidCaravan && voidCaravan.Journey?.tunnel == this) 
        || (o is WorldObject_VoidTunnelAmbush site && site.Journey?.tunnel == this));

    internal bool HasExpeditions => Expeditions.Any();

    public override void Destroy()
    {
        foreach (WorldObject expedition in Expeditions.ToList())
        {
            if (expedition is WorldObject_VoidTunnelCaravan caravan)
            {
                caravan.LoseExpedition();
            }
            else
            {
                expedition.Destroy();
            }
        }
        base.Destroy();
    }

    public override string GetInspectString() => entrance == null ? base.GetInspectString() : DangerReport;

    public void SendCaravan(Caravan caravan)
    {
        if (caravan.Tile != Tile || !CaravanArrivalAction_EnterVoidTunnel.CanEnter(caravan, this))
            return;

        if (!WorldObject_VoidTunnelCaravan.EnterTunnel(caravan, this))
        {
            Messages.Message("TSOA_VoidGateTunnelDepartureFailed".Translate(), caravan, MessageTypeDefOf.RejectInput);
        }
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
    {
        foreach (FloatMenuOption option in base.GetFloatMenuOptions(caravan))
            yield return option;

        foreach (FloatMenuOption option in CaravanArrivalActionUtility.GetFloatMenuOptions(
            () => CaravanArrivalAction_EnterVoidTunnel.CanEnter(caravan, this),
            () => new CaravanArrivalAction_EnterVoidTunnel(this),
            "TSOA_VoidGateEnterTunnelTo".Translate(entrance?.Map?.Parent?.Label ?? Label),
            caravan,
            Tile,
            this))
        {
            yield return option;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref entrance, "entrance");
    }
}
