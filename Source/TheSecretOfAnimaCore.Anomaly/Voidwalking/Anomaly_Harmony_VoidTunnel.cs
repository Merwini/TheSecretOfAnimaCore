using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace tsoa.core.anomaly;

[HarmonyPatch]
internal static class Anomaly_Harmony_VoidTunnel
{
    

    [HarmonyPostfix, HarmonyPatch(typeof(Building_GravEngine), nameof(Building_GravEngine.CanLaunch))]
    private static void CanLaunch(Building_GravEngine __instance, ref AcceptanceReport __result)
    {
        if (__result.Accepted && VoidGateUtility.GateBlockingLaunch(__instance) != null)
        {
            __result = "TSOA_VoidGateCloseBeforeLaunch".Translate();
        }
    }

    // In case gate opens after takeoff starts
    [HarmonyPrefix, HarmonyPatch(typeof(WorldComponent_GravshipController), nameof(WorldComponent_GravshipController.InitiateTakeoff))]
    private static bool InitiateTakeoff(Building_GravEngine __0)
    {
        Building_VoidGateEntrance gate = VoidGateUtility.GateBlockingLaunch(__0);
        if (gate == null)
            return true;

        Messages.Message("TSOA_VoidGateCloseBeforeLaunch".Translate(), gate, MessageTypeDefOf.RejectInput);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Caravan_PathFollower), nameof(Caravan_PathFollower.MovingNow), MethodType.Getter)]
    private static bool MovingNow(Caravan_PathFollower __instance, ref bool __result)
    {
        if (__instance.caravan is not WorldObject_VoidTunnelCaravan voidCaravan)
            return true;

        __result = voidCaravan.MovingThroughTunnel;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Caravan), nameof(Caravan.NightResting), MethodType.Getter)]
    private static bool NightResting(Caravan __instance, ref bool __result)
    {
        if (__instance is not WorldObject_VoidTunnelCaravan voidCaravan)
            return true;

        __result = voidCaravan.NightRestingInTunnel;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Caravan_PathFollower), nameof(Caravan_PathFollower.StartPath))]
    private static bool StartPath(Caravan_PathFollower __instance) => __instance.caravan is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(FloatMenuMakerWorld), nameof(FloatMenuMakerWorld.TryMakeFloatMenu))]
    private static bool TryMakeFloatMenu(Caravan __0, ref bool __result)
    {
        if (__0 is not WorldObject_VoidTunnelCaravan)
            return true;
            
        __result = true;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CaravanMergeUtility), nameof(CaravanMergeUtility.CloseToEachOther))]
    private static bool CanMerge(Caravan __0, Caravan __1) =>
        __0 is not WorldObject_VoidTunnelCaravan && __1 is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(TransportersArrivalAction_GiveToCaravan), nameof(TransportersArrivalAction_GiveToCaravan.CanGiveTo))]
    private static bool CanDeliver(Caravan __1) => __1 is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(Caravan_ForageTracker), nameof(Caravan_ForageTracker.ForageTrackerTickInterval))]
    private static bool Forage(Caravan_ForageTracker __instance) => __instance.caravan is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(VirtualPlantsUtility), nameof(VirtualPlantsUtility.CanEatVirtualPlants))]
    private static bool Graze(Pawn __0) => __0.GetCaravan() is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(CaravanPollutionUtility), nameof(CaravanPollutionUtility.CheckDamageFromPollution))]
    private static bool Pollution(Caravan __0) => __0 is not WorldObject_VoidTunnelCaravan;

    [HarmonyPrefix, HarmonyPatch(typeof(PsychicRitualRoleAssignments), nameof(PsychicRitualRoleAssignments.IsChanter))]
    private static bool IsChanter(PsychicRitualRoleAssignments __instance, Pawn pawn, ref bool __result)
    {
        if (__instance.roleAssignments.ContainsKey(Anomaly_MiscDefOf.TSOA_VoidGateChanter) && __instance.roleAssignments[Anomaly_MiscDefOf.TSOA_VoidGateChanter].Contains(pawn))
        {
            __result = true;
            return false;
        }
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PsychicRitualRoleAssignments), nameof(PsychicRitualRoleAssignments.TryAssignSpectate))]
    private static void TryAssignSpectate(PsychicRitualRoleAssignments __instance, Pawn pawn, ref Pawn insertBefore, ref bool __result)
    {
        if (__result || __instance.IsChanter(pawn))
            return;

        __result = __instance.TryAssign(pawn, Anomaly_MiscDefOf.TSOA_VoidGateChanter, out _, PsychicRitualRoleDef.Context.Dialog_BeginPsychicRitual, insertBefore);
    }
}
