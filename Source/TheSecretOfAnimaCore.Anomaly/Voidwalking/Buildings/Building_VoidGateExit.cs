using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace tsoa.core.anomaly;

public class Building_VoidGateExit : Building_VoidGateEndpoint
{
    protected override string LoadLabelKey => "TSOA_VoidGateLoadReturn";
    protected override string LoadDescKey => "TSOA_VoidGateReturnDesc";

    public Building_VoidGateExit()
    {
        gateMode = GateMode.VoidDiveStarted;
    }

    protected override string DepartureBlockReason()
    {
        if (PartnerGate is not Building_VoidGateEntrance { Spawned: true, IsGateOpen: true }
            || PartnerGate.PartnerGate != this)
            return "TSOA_VoidGateEntranceMissing".Translate();
        return null;
    }

    internal void ConfirmReturn(List<Pawn> returning, Action<List<Pawn>> onConfirmed, List<Pawn> previouslyConfirmed = null)
    {
        List<Pawn> leftBehind = Map.mapPawns.AllPawns
            .Where(p => !p.Dead && !p.Destroyed && (p.Faction == Faction.OfPlayer || p.IsPrisonerOfColony))
            .Except(returning)
            .ToList();
        if (leftBehind.Count == 0 || (previouslyConfirmed != null && leftBehind.All(previouslyConfirmed.Contains)))
        {
            onConfirmed(leftBehind);
            return;
        }

        string names = string.Join(", ", leftBehind.Select(p => p.LabelShortCap));
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("TSOA_VoidGateLeaveBehindWarning".Translate(names),
            () => onConfirmed(leftBehind), destructive: true));
    }

    protected override bool TryDepart(List<Pawn> pawns, out string reason)
    {
        reason = "TSOA_VoidGateTransferFailed".Translate();
        Building_VoidGateEntrance entrance = (Building_VoidGateEntrance)PartnerGate;
        if (!CrossGate(pawns, entrance))
            return false;
        entrance.CloseGate();
        return true;
    }
}
