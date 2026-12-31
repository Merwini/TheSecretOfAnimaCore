using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace tsoa.core.anomaly;

// Reuse the caravan selectors and inventory accounting without opening the surface route planner.
public class Dialog_FormVoidExpedition : Dialog_FormCaravan
{
    private readonly Building_VoidGateEndpoint gate;
    private readonly WorldObject_VoidTunnelAmbush ambush;
    private readonly List<TransferableUIUtility.ExtraInfo> expeditionInfo = new();

    private bool ReturningFromDive => gate is Building_VoidGateExit;

    public Dialog_FormVoidExpedition(Building_VoidGateEndpoint gate) : base(gate.Map, mapAboutToBeRemoved: gate is Building_VoidGateExit)
    {
        this.gate = gate;
    }

    public Dialog_FormVoidExpedition(WorldObject_VoidTunnelAmbush ambush) : base(ambush.Map, reform: true)
    {
        this.ambush = ambush;
        closeOnCancel = true;
    }

    public override void PostOpen()
    {
        thisWindowInstanceEverOpened = true; // so it skips Find.WorldRoutePlanner.Start()
        base.PostOpen();
        autoSelectTravelSupplies = false;

        // Dive returns preselect everyone but allow the player to change the selection.
        if (!ReturningFromDive)
        {
            CalculateAndRecacheTransferables();
        }
        else
        {
            transferables = new();
            
            AddPawnsToTransferables();

            AddItemsToTransferablesVoid();

            CaravanUIUtility.CreateCaravanTransferableWidgets(transferables, out pawnsTransfer, out itemsTransfer, out travelSuppliesTransfer, "FormCaravanColonyThingCountTip".Translate(), IgnoreInventoryMode, () => MassCapacity - MassUsage, false, map.Tile);
            
            Notify_TransferablesChanged();
        }

        pawnsTransfer.drawForagedFoodPerDay = false;
        if (!map.Tile.Valid)
        {
            itemsTransfer.drawDaysUntilRot = false;
            travelSuppliesTransfer.drawDaysUntilRot = false;
        }
    }

    public override void DoWindowContents(Rect inRect)
    {
        Rect rect = new(0f, 0f, inRect.width, 35f);
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, (reform ? "TSOA_VoidGateCaravanReform" : "TSOA_VoidGateForm").Translate());
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        DrawExpeditionInfo(new Rect(12f, 35f, inRect.width - 24f, 40f));

        tabsList.Clear();
        tabsList.Add(new TabRecord("PawnsTab".Translate(), () =>
        {
            tab = Tab.Pawns;
        }, tab == Tab.Pawns));
        tabsList.Add(new TabRecord("ItemsTab".Translate(), () =>
        {
            tab = Tab.Items;
        }, tab == Tab.Items));
        tabsList.Add(new TabRecord("TravelSupplies".Translate(), () =>
        {
            tab = Tab.TravelSupplies;
        }, tab == Tab.TravelSupplies));

        Rect panel = inRect;
        panel.yMin += 119f;
        Widgets.DrawMenuSection(panel);
        TabDrawer.DrawTabs(panel, tabsList);
        tabsList.Clear();
        panel = panel.ContractedBy(17f);
        panel.height += 17f;
        Widgets.BeginGroup(panel);
        Rect content = panel.AtZero();
        DoExpeditionButtons(content);
        Rect listRect = content;
        listRect.yMax -= 76f;
        bool anythingChanged = false;
        switch (tab)
        {
            case Tab.Pawns:
                pawnsTransfer.OnGUI(listRect, out anythingChanged);
                break;
            case Tab.Items:
                itemsTransfer.OnGUI(listRect, out anythingChanged);
                break;
            case Tab.TravelSupplies:
                // Vanilla auto-selection requires a surface route to calculate food.
                travelSuppliesTransfer.OnGUI(listRect, out anythingChanged);
                break;
        }
        if (anythingChanged)
        {
            Notify_TransferablesChanged();
        }
        Widgets.EndGroup();
    }

    // DrawCaravanInfo errors without a valid tile
    private void DrawExpeditionInfo(Rect rect)
    {
        expeditionInfo.Clear();
        expeditionInfo.Add(new TransferableUIUtility.ExtraInfo(
            "Mass".Translate(),
            $"{MassUsage.ToStringEnsureThreshold(MassCapacity, 0)} / {MassCapacity:F0} " + "kg".Translate(),
            CaravanUIUtility.GetMassColor(MassUsage, MassCapacity, true),
            CaravanUIUtility.GetMassTip(MassUsage, MassCapacity, cachedMassCapacityExplanation, null, null, null, true),
            lastMassFlashTime));
        TransferableUIUtility.DrawExtraInfo(expeditionInfo, rect);
    }

    private void DoExpeditionButtons(Rect rect)
    {
        Rect acceptRect = new(rect.width - BottomButtonSize.x, rect.height - 55f - 17f, BottomButtonSize.x, BottomButtonSize.y);
        if (Widgets.ButtonText(acceptRect, "Accept".Translate()))
        {
            AcceptExpedition();
        }
        if (Widgets.ButtonText(new Rect(0f, acceptRect.y, BottomButtonSize.x, BottomButtonSize.y), "CancelButton".Translate()))
        {
            Close();
        }
    }

    public override void OnAcceptKeyPressed() => AcceptExpedition();

    private void AcceptExpedition()
    {
        List<Pawn> pawns = TransferableUtility.GetPawnsFromTransferables(transferables);

        string reason = ambush == null ? gate.CheckForPawnBlockingReason(pawns) : ambush.GetReformBlockingReason();
        if (reason == null && !pawns.Any(VoidGateUtility.CanLead))
        {
            reason = "TSOA_VoidGateNeedsColonist".Translate();
        }
        if (reason == null && MassUsage > MassCapacity)
        {
            FlashMass();
            reason = "TooBigCaravanMassUsage".Translate();
        }
        if (reason == null && (VoidGateUtility.HasShuttle(pawns) || transferables.Any(t => t.CountToTransfer > 0 && t.AnyThing.GetInnerIfMinified() is Building_PassengerShuttle)))
        {
            reason = "TSOA_VoidGateNoShuttles".Translate();
        }
        if (reason != null)
        {
            Messages.Message(reason, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (ambush != null)
        {
            if (pawns.Any(p => (p.CarriedBy is Pawn carrier && !pawns.Contains(carrier)) || (p.carryTracker?.CarriedThing is Pawn passenger && !pawns.Contains(passenger))))
            {
                Messages.Message("TSOA_VoidGateSelectCarrier".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            if (!CheckForErrors(pawns))
                return;

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("TSOA_VoidGateLeaveAmbush".Translate(), () =>
            {
                AddItemsFromTransferablesToRandomInventories(pawns);
                ambush.Reform(pawns);
                Close();
            }, destructive: true));

            return;
        }

        foreach (TransferableOneWay selection in transferables)
        {
            if (selection.CountToTransfer <= 0 || selection.AnyThing is Pawn)
                continue;

            int available = 0;
            foreach (Thing item in selection.things)
            {
                if (item.SpawnedParentOrMe is Thing target && pawns.Any(p => VoidGateUtility.CanLead(p) && p.CanReach(target, PathEndMode.Touch, Danger.Deadly)))
                {
                    available += item.stackCount;
                }

                if (available >= selection.CountToTransfer)
                    break;
            }
            if (available < selection.CountToTransfer)
            {
                Messages.Message("CaravanItemIsUnreachableMulti".Translate(selection.CountToTransfer, selection.ThingDef.label), MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
        }
        
        if (gate is Building_VoidGateExit exit)
        {
            exit.ConfirmReturn(pawns, leftBehind => StartFormation(pawns, leftBehind));
            return;
        }
        StartFormation(pawns);
    }

    private void StartFormation(List<Pawn> pawns, List<Pawn> confirmedLeftBehind = null)
    {
        IntVec3 packingSpot = map.listerThings.ThingsOfDef(ThingDefOf.CaravanPackingSpot)
            .Where(t => t.Position.Standable(map) && map.reachability.CanReach(gate.InteractionCell, t.Position,
                PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
            .OrderBy(t => t.Position.DistanceToSquared(gate.InteractionCell))
            .FirstOrDefault()?.Position ?? gate.InteractionCell;
        LordJob_FormVoidExpedition.Start(pawns, transferables, gate, packingSpot, confirmedLeftBehind);
        Close();
    }

    private void AddItemsToTransferablesVoid()
    {
        foreach (Thing item in CaravanFormingUtility.AllReachableColonyItems(map, true, true, false))
        {
            AddToTransferables(item);
        }
    }
}
