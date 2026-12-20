using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Noise;

namespace tsoa.core.anomaly;

public class GenStep_VoidTunnelAmbush : GenStep_MetalHell
{
    public FloatRange clearWidth = new(15f, 47f);
    public override int SeedPart => 58321047;

    public override void Generate(Map map, GenStepParams parms)
    {
        Vector3 axis = Vector3Utility.FromAngleFlat(Rand.Range(0f, 360f));
        float halfWidth = clearWidth.RandomInRange * 0.5f;
        Perlin noise = new(perlinFrequency, perlinLacunarity, perlinPersistence, perlinOctaves, Rand.Range(0, int.MaxValue), QualityMode.Medium);
        List<IntVec3> massCells = new();
        IntVec3 center = map.Center;

        foreach (IntVec3 cell in map.AllCells)
        {
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Gravel);
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Voidmetal);

            IntVec3 offset = cell - center;
            float along = offset.x * axis.x + offset.z * axis.z;
            float across = offset.z * axis.x - offset.x * axis.z;

            // Don't let it get too narrow
            if (Mathf.Abs(across) < 6f)
                continue;

            float bend = 7f * (float)noise.GetValue(along * 0.65f, 0, 0);
            float depth = Mathf.Abs(across - bend) - halfWidth + 5f * noise.GetValue(cell);
            if (depth >= 2f)
            {
                GenSpawn.Spawn(ThingDefOf.VoidmetalWall, cell, map);
            }
            else if (depth >= 0f || (depth >= -3f && Rand.Chance(0.05f)))
            {
                massCells.Add(cell);
            }
        }

        List<ThingDef> masses = new List<ThingDef>
		{
			ThingDefOf.VoidmetalMassSmall,
			ThingDefOf.VoidmetalMassMedium,
			ThingDefOf.VoidmetalMassLarge
		};
        massCells.Shuffle();
        foreach (IntVec3 cell in massCells)
        {
            ThingDef mass = masses.RandomElement();
            if (CanPlaceMass(map, cell, mass))
            {
                GenSpawn.Spawn(mass, cell, map);
            }
        }

        MapGenerator.PlayerStartSpot = center;
        if (map.Parent is WorldObject_VoidTunnelAmbush site)
        {
            float distance = (center.x - 10f) / Mathf.Max(Mathf.Abs(axis.x), Mathf.Abs(axis.z));
            site.EndOffset = new IntVec3(Mathf.RoundToInt(axis.x * distance), 0, Mathf.RoundToInt(axis.z * distance));
            if (!site.Flanked)
            {
                MapGenerator.PlayerStartSpot = center - site.EndOffset;
            }
        }
    }

    private static bool CanPlaceMass(Map map, IntVec3 cell, ThingDef mass)
    {
        foreach (IntVec3 occupied in GenAdj.CellsOccupiedBy(cell, Rot4.North, mass.size))
        {
            if (!occupied.InBounds(map) || !map.thingGrid.ThingsListAt(occupied).NullOrEmpty())
                return false;
        }
        return true;
    }
}
