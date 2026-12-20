using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace tsoa.core.anomaly;

public partial class WorldObject_VoidTunnelCaravan
{
    private const int AmbushCheckInterval = 250;
    private const float FlankedPointsFactor = 0.8f;
    private const int MapSize = 75;
    private const int AmbushCooldown = GenDate.TicksPerHour * 2; // 2 hours grace period after an ambush before another can occur
    private static readonly float[] MeanDaysBetweenAmbushes = { float.PositiveInfinity, 3f, 2f, 1f, 0.5f, 0.25f };
    private bool ambushQueued;

    internal static bool CanAmbush(int tier, int experienced) => tier >= 5 || experienced < tier;

    private void CheckIfAmbush(int delta)
    {
        if (journey.ambushGracePeriodTicks > 0)
        {
            journey.ambushGracePeriodTicks = Math.Max(0, journey.ambushGracePeriodTicks - delta);
            return;
        }
        if (!this.IsHashIntervalTick(AmbushCheckInterval, delta))
            return;

        int dangerTier = journey.tunnel.DangerTier;
        if (!CanAmbush(dangerTier, journey.ambushesExperienced)
            || !Rand.MTBEventOccurs(MeanDaysBetweenAmbushes[dangerTier], GenDate.TicksPerDay, AmbushCheckInterval))
            return;

        QueueAmbush();
    }

    private void QueueAmbush()
    {
        if (ambushQueued)
            return;

        ambushQueued = true;
        LongEventHandler.QueueLongEvent(BeginAmbush, "GeneratingMapForNewEncounter", false, null);
    }

    private void BeginAmbush()
    {
        ambushQueued = false;
        if (!Spawned || !journey.Open || !PawnsListForReading.Any(IsOwner))
            return;

        journey.ambushGracePeriodTicks = GenDate.TicksPerHour;
        PlanetTile tile = FindAmbushTile();

        if (!tile.Valid)
            return;

        float points = StorytellerUtility.DefaultThreatPointsNow(this);
        bool flanked = Rand.Bool;
        var groups = EligibleAmbushGroups(tile, flanked ? points * FlankedPointsFactor / 2f : points);
        if (flanked && groups.Count == 0)
        {
            flanked = false;
            groups = EligibleAmbushGroups(tile, points);
        }
        if (groups.Count == 0)
            return;

        var site = (WorldObject_VoidTunnelAmbush)WorldObjectMaker.MakeWorldObject(Anomaly_MiscDefOf.TSOA_VoidTunnelAmbushSite);
        site.Flanked = flanked;
        site.Tile = tile;
        site.sourceMap = journey.tunnel.Entrance.Map;
        site.mapGenerator = site.def.mapGenerator;
        site.SetFaction(Faction);
        Find.WorldObjects.Add(site);
        try
        {
            Map map = MapGenerator.GenerateMap(new IntVec3(MapSize, 1, MapSize), site, site.MapGeneratorDef, isPocketMap: true);
            IntVec3 caravanSpot = flanked ? map.Center : map.Center - site.EndOffset;
            List<IntVec3> cells = VoidGateUtility.ArrivalCells(map, caravanSpot, pawns.Count);
            if (cells == null || site.EndOffset == IntVec3.Zero || !TrySpawnAmbushers(map, site, groups))
            {
                site.Destroy();
                return;
            }

            journey.caravanName = Name;
            site.Journey = journey;
            int index = 0;
            CaravanEnterMapUtility.Enter(this, map, _ => cells[index++], CaravanDropInventoryMode.DoNotDrop, draftColonists: true);
            journey.ambushesExperienced++;
            journey.ambushGracePeriodTicks = AmbushCooldown;

            CameraJumper.TryJump(new TargetInfo(caravanSpot, map));
            Find.LetterStack.ReceiveLetter("TSOA_VoidGateCaravanAmbushLetter".Translate(), "TSOA_VoidGateCaravanAmbushText".Translate(Label), LetterDefOf.ThreatBig, new LookTargets(caravanSpot, map));
        }
        catch (Exception ex)
        {
            Log.Error($"[TSOA] Void tunnel ambush failed: {ex}");
            if (Spawned && site.Journey == null && !site.Destroyed)
            {
                site.Destroy();
            }
        }
    }

    private static List<(PawnGroupMaker maker, PawnGroupMakerParms parms)> EligibleAmbushGroups(PlanetTile tile, float points)
    {
        List<(PawnGroupMaker, PawnGroupMakerParms)> groups = new();
        Faction entities = Faction.OfEntities;

        foreach (PawnGroupMaker pgm in entities.def.pawnGroupMakers)
        {
            if (pgm.kindDef == null || pgm.commonality <= 0f)
                continue;

            // StringBuilder sb = new();
            // sb.AppendLine($"Evaluating pawn group maker with kindDef {pgm.kindDef.defName} and commonality {pgm.commonality} with points {points}");
            // foreach (var pawnKind in pgm.options.Select(o => o.kind))
            // {
            //     sb.AppendLine($"PawnKind {pawnKind.defName} with combatPower {pawnKind.combatPower}");
            // }

            PawnGroupMakerParms parms = new()
            {
                faction = entities,
                groupKind = pgm.kindDef,
                points = points,
                tile = tile,
                generateFightersOnly = true,
                dontUseSingleUseRocketLaunchers = true
            };
            if (points >= entities.def.MinPointsToGeneratePawnGroup(pgm.kindDef, parms) && pgm.CanGenerateFrom(parms))
            {
                groups.Add((pgm, parms));
                // sb.AppendLine("ADDED");
            }
            //Log.Message(sb.ToString());
        }
        return groups;
    }

    private static bool TrySpawnAmbushers(Map map, WorldObject_VoidTunnelAmbush site, List<(PawnGroupMaker maker, PawnGroupMakerParms parms)> groups)
    {
        IntVec3 first = map.Center + site.EndOffset;
        IntVec3 second = map.Center - site.EndOffset;
        if (!map.reachability.CanReach(map.Center, first, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)
            || !map.reachability.CanReach(map.Center, second, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
            return false;

        while (groups.TryRandomElementByWeight(group => group.maker.commonality, out var group))
        {
            groups.Remove(group);
            List<Pawn> enemies = group.maker.GeneratePawns(group.parms).ToList();
            if (enemies.Count == 0)
                continue;

            int firstCount = enemies.Count;
            if (site.Flanked)
            {
                enemies.AddRange(group.maker.GeneratePawns(group.parms));
            }

            List<IntVec3> cells = VoidGateUtility.ArrivalCells(map, first, firstCount, site.Flanked ? 12f : 24f);
            List<IntVec3> other = site.Flanked ? VoidGateUtility.ArrivalCells(map, second, enemies.Count - firstCount) : null;
            if (cells == null || (site.Flanked && other == null))
            {
                foreach (Pawn enemy in enemies)
                {
                    Find.WorldPawns.PassToWorld(enemy, PawnDiscardDecideMode.Discard);
                }
                continue;
            }

            if (site.Flanked)
            {
                cells.AddRange(other);
            }
            for (int i = 0; i < enemies.Count; i++)
            {
                GenSpawn.Spawn(enemies[i], cells[i], map);
            }
            Faction entities = group.parms.faction;
            LordMaker.MakeNewLord(entities, new LordJob_AssaultColony(entities, canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, enemies);
            return true;
        }
        return false;
    }

    private PlanetTile FindAmbushTile()
    {
        Vector3 direction = DrawPos.normalized;
        PlanetTile current = journey.position < 0.5d ? journey.entranceTile : journey.exitTile;
        float alignment = Vector3.Dot(direction, Find.WorldGrid.GetTileCenter(current).normalized);
        List<PlanetTile> neighbors = new();
        while (true)
        {
            PlanetTile previous = current;
            Find.WorldGrid.GetTileNeighbors(previous, neighbors);
            foreach (PlanetTile neighbor in neighbors)
            {
                float dot = Vector3.Dot(direction, Find.WorldGrid.GetTileCenter(neighbor).normalized);
                if (dot > alignment)
                {
                    current = neighbor;
                    alignment = dot;
                }
            }
            if (current == previous)
                break;
        }

        bool Available(PlanetTile tile) => !Find.WorldObjects.AnyWorldObjectAt(tile);
        if (GenWorldClosest.TryFindClosestTile(current, Available, out PlanetTile result, 512))
            return result;

        return GenWorldClosest.TryFindClosestTile(journey.exitTile, Available, out result, 128) ? result : PlanetTile.Invalid;
    }
}
