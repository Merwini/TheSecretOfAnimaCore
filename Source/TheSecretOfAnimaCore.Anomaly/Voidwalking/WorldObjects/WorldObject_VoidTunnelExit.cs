using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace tsoa.core.anomaly;

public class WorldObject_VoidTunnelExit : WorldObject
{
    private const float SafeDays = 3f;
    private const float LowDays = 3f;
    private const float MediumDays = 3f;
    private const float HighDays = 3f;

    private const float LowStartMtbDays = 4f;
    private const float MediumStartMtbDays = 2f;
    private const float HighStartMtbDays = 1f;
    private const float HighEndMtbDays = 0.5f;

    private Building_VoidGateEntrance entrance;
    public Building_VoidGateEntrance Entrance { get => entrance; set => entrance = value; }

    public float DaysOpen => (GenTicks.TicksGame - creationGameTicks) / (float)GenDate.TicksPerDay;
    public (string labelKey, float mtbDays, float threatFactor) Danger => CalculateDanger(entrance.RitualQuality, DaysOpen);
    public string DangerReport => "TSOA_VoidGateDanger".Translate(Danger.labelKey.Translate());

    private static (string labelKey, float mtbDays, float threatFactor) CalculateDanger(float quality, float daysOpen)
    {
        // Measure time from the start of LOW. Negative values are the remaining SAFE period.
        const float highStart = LowDays + MediumDays;
        const float highEnd = highStart + HighDays;
        float initialDays = quality switch
        {
            >= 0.5f => GenMath.LerpDoubleClamped(0.5f, 1f, 0f, -SafeDays, quality),
            >= 0.25f => GenMath.LerpDouble(0.25f, 0.5f, LowDays, 0f, quality),
            _ => GenMath.LerpDoubleClamped(0f, 0.25f, highStart, LowDays, quality)
        };
        float days = initialDays + daysOpen;
        if (days < 0f)
            return ("TSOA_VoidGateDangerSafe", float.PositiveInfinity, 1f);

        float threatFactor = GenMath.LerpDoubleClamped(0f, highEnd, 1f, 2f, days);
        if (days < LowDays)
            return ("TSOA_VoidGateDangerLow", GenMath.LerpDouble(0f, LowDays, LowStartMtbDays, MediumStartMtbDays, days), threatFactor);

        if (days < highStart)
            return ("TSOA_VoidGateDangerMedium", GenMath.LerpDouble(LowDays, highStart, MediumStartMtbDays, HighStartMtbDays, days), threatFactor);

        return ("TSOA_VoidGateDangerHigh", GenMath.LerpDoubleClamped(highStart, highEnd, HighStartMtbDays, HighEndMtbDays, days), threatFactor);
    }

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
