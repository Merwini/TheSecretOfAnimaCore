using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace tsoa.core;

public class IncidentWorker_AnimaBranchDrop : IncidentWorker
{
    private const int MaxDropDistance = 3;

    private static readonly Pair<int, float>[] CountChance = new Pair<int, float>[4]
    {
        new Pair<int, float>(1, 1f),
        new Pair<int, float>(2, 0.95f),
        new Pair<int, float>(3, 0.7f),
        new Pair<int, float>(4, 0.4f)
    };

    private int RandomCountToDrop
    {
        get
        {
            float x2 = (float)Find.TickManager.TicksGame / 3600000f;
            float timePassedFactor = Mathf.Clamp(GenMath.LerpDouble(0f, 1.2f, 1f, 0.1f, x2), 0.1f, 1f);
            return CountChance.RandomElementByWeight((Pair<int, float> x) => (x.First == 1) ? x.Second : (x.Second * timePassedFactor)).First;
        }
    }

    public override bool CanFireNowSub(IncidentParms parms)
    {
        if (!base.CanFireNowSub(parms))
        {
            return false;
        }
        Map map = (Map)parms.target;
        return GetRandomAnimaTree(map) != null;
    }

    public override bool TryExecuteWorker(IncidentParms parms)
    {
        Map map = (Map)parms.target;

        Thing animaTree = GetRandomAnimaTree(map);
        if (animaTree == null)
            return false;

        int count = RandomCountToDrop;
        List<IntVec3> dropCells = GenRadial.RadialCellsAround(animaTree.Position, MaxDropDistance, useCenter: false)
            .InRandomOrder()
            .Where(cell => CanDropBranchAt(cell, map))
            .Take(count)
            .ToList();

        if (dropCells.Count == 0)
            return false;

        ThingDef branchDef = ThingDef.Named("TSOA_AnimaBranch");
        Thing firstBranch = null;
        foreach (IntVec3 cell in dropCells)
        {
            Thing branch = GenSpawn.Spawn(branchDef, cell, map);
            if (branch == null)
                continue;

            firstBranch ??= branch;
            SpawnDustPuff(cell, map);
        }

        if (firstBranch == null)
            return false;

        Messages.Message("TSOA_MessageAnimaBranchDrop".Translate(), new TargetInfo(firstBranch.Position, map), MessageTypeDefOf.NeutralEvent);
        return true;
    }

    private static bool CanDropBranchAt(IntVec3 cell, Map map)
    {
        return cell.InBounds(map) && cell.Walkable(map) && cell.GetThingList(map).All(thing => thing is Plant && thing.def.plant is { IsTree: false });
    }

    private static void SpawnDustPuff(IntVec3 cell, Map map)
    {
        FleckMaker.ThrowDustPuff(cell.ToVector3Shifted(), map, 1f);
    }

    // large maps can spawn a second tree, don't want to just do First and then have it always be the one far from the player
    private Thing GetRandomAnimaTree(Map map)
    {
        List<Thing> trees = GetAllAnimaTrees(map);
        if (trees.NullOrEmpty())
        {
            return null;
        }
        return trees.RandomElement();
    }

    private List<Thing> GetAllAnimaTrees(Map map)
    {
        return map.listerThings.ThingsOfDef(ThingDef.Named("Plant_TreeAnima"));
    }
}
