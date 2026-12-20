using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace tsoa.core.anomaly;

public class LordJob_FormVoidExpedition : LordJob_FormAndSendCaravan
{
    private Building_VoidGateEndpoint gate;
    public Building_VoidGateEndpoint Gate => gate;
    // Consent lasts only for this formation. After loading a save, ask again before leaving anyone behind.
    private List<Pawn> confirmedLeftBehind;

    public LordJob_FormVoidExpedition()
    {
    }

    private LordJob_FormVoidExpedition(Building_VoidGateEndpoint gate, IntVec3 packingSpot, List<Pawn> downed, List<TransferableOneWay> items) : base(items, downed, packingSpot, gate.InteractionCell, gate.Map.Tile, PlanetTile.Invalid)
    {
        this.gate = gate;
    }

    // Basically copied from CaravanFormingUtility
    internal static void Start(List<Pawn> pawns, List<TransferableOneWay> transferables, Building_VoidGateEndpoint gate, IntVec3 packingSpot, List<Pawn> confirmedLeftBehind = null)
    {
        List<Pawn> mobilePawns = pawns.Where(p => !p.Downed).ToList();
        List<TransferableOneWay> items = transferables.Where(t => t.CountToTransfer > 0 && t.HasAnyThing && t.AnyThing is not Pawn).ToList();
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
        }

        LordJob_FormVoidExpedition lordJob = new(gate, packingSpot, pawns.Where(p => p.Downed).ToList(), items)
        {
            confirmedLeftBehind = confirmedLeftBehind
        };
        LordMaker.MakeNewLord(Faction.OfPlayer, lordJob, gate.Map, mobilePawns);
        for (int i = 0; i < mobilePawns.Count; i++)
        {
            Pawn pawn = mobilePawns[i];
            if (pawn.Spawned)
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }
        Messages.Message("CaravanFormationProcessStarted".Translate(), gate, MessageTypeDefOf.PositiveEvent, historical: false);
    }

    // Mainly use vanilla caravan forming logic, but try to send through the gate instead of forming a normal caravan on the world map
    public override StateGraph CreateGraph()
    {
        StateGraph graph = base.CreateGraph();
        Transition departure = graph.transitions.Single(t => t.target is LordToil_End && t.sources.Contains(leave));
        TransitionAction_Custom send = departure.preActions.OfType<TransitionAction_Custom>().Single(a => a.action == SendCaravan);
        send.action = SendVoidCaravan;

        return graph;
    }

    private void SendVoidCaravan()
    {
        caravanSent = true;
        if (gate?.Spawned != true)
            return;

        List<Pawn> departing = lord.ownedPawns.Concat(downedPawns.Where(p => !p.Dead && !p.Destroyed)).Distinct().ToList();
        if (gate is Building_VoidGateExit exit)
        {
            // The group can change while packing, for example if the player forces an early departure.
            exit.ConfirmReturn(departing, _ => exit.QueueDeparture(departing), confirmedLeftBehind);
            return;
        }
        gate.QueueDeparture(departing);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref gate, "gate");
    }
}
