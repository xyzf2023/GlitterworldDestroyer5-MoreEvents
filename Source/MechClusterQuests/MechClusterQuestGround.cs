using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechClusterQuests;

internal sealed class MechClusterQuestGround
{
    private const int ProtectedCell = 1000000;
    private readonly Map map;
    private readonly long[,] terrainCosts;

    internal MechClusterQuestGround(Map map)
    {
        this.map = map;
        terrainCosts = new long[map.Size.x + 1, map.Size.z + 1];
        // 同一张地图要为数张大蓝图选址，用矩形前缀和避免反复扫描整块地面。
        for (int x = 0; x < map.Size.x; x++)
            for (int z = 0; z < map.Size.z; z++)
            {
                IntVec3 cell = new(x, 0, z);
                terrainCosts[x + 1, z + 1] = Cost(cell) + terrainCosts[x, z + 1] +
                    terrainCosts[x + 1, z] - terrainCosts[x, z];
            }
    }

    private int Cost(IntVec3 cell)
    {
        Building edifice = cell.GetEdifice(map);
        if ((edifice != null && !(edifice.def.mineable && edifice.def.destroyable)) ||
            cell.GetThingList(map).Any(t => t.def.preventSkyfallersLandingOn))
            return ProtectedCell;
        if (edifice != null || cell.GetRoof(map) == RoofDefOf.RoofRockThick)
            return 4;
        return cell.GetAffordances(map).Contains(TerrainAffordanceDefOf.Heavy) && cell.Standable(map) ? 0 : 1;
    }

    internal IntVec3 FindOffset(CellRect bounds, List<CellRect> reserved)
    {
        IntVec3 prefer = CellRect.WholeMap(map).ContractedBy(Math.Min(map.Size.x, map.Size.z) / 4).RandomCell;
        IntVec3 best = IntVec3.Invalid;
        long bestScore = long.MaxValue;
        CellRect search = CellRect.WholeMap(map).ContractedBy(GenGrid.NoBuildEdgeWidth);
        foreach (IntVec3 center in search)
        {
            IntVec3 offset = center - bounds.CenterCell;
            CellRect rect = bounds.MovedBy(offset);
            if (!search.Contains(rect.Min) || !search.Contains(rect.Max) || reserved.Any(r => r.Overlaps(rect)))
                continue;
            long cost = terrainCosts[rect.maxX + 1, rect.maxZ + 1] + terrainCosts[rect.minX, rect.minZ] -
                terrainCosts[rect.minX, rect.maxZ + 1] - terrainCosts[rect.maxX + 1, rect.minZ];
            long score = cost * map.cellIndices.NumGridCells * 2L + center.DistanceToSquared(prefer);
            if (cost >= ProtectedCell || score >= bestScore || !center.Standable(map) ||
                !map.reachability.CanReachMapEdge(center, TraverseParms.For(TraverseMode.PassDoors)))
                continue;
            best = offset;
            bestScore = score;
        }
        if (!best.IsValid)
            throw new InvalidOperationException($"任务地图没有可独立布置 {bounds.Size} 集群的地块。");
        return best;
    }

    internal void Prepare(MechClusterSketch formation)
    {
        foreach (SketchThing thing in formation.buildingsSketch.Things)
        {
            foreach (IntVec3 cell in thing.OccupiedRect)
            {
                if (cell.GetEdifice(map) is { def.mineable: true } rock)
                    rock.Destroy();
                if (cell.GetRoof(map) == RoofDefOf.RoofRockThick)
                    map.roofGrid.SetRoof(cell, null);
                foreach (Thing obstacle in cell.GetThingList(map).ToList())
                    if (obstacle is Plant && !GenConstruct.CanPlaceBlueprintOver(thing.def, obstacle.def))
                        obstacle.Destroy();
            }
            if (thing.CanBuildOnTerrain(thing.pos, map))
                continue;
            TerrainDef ground = map.Biome.TerrainForAffordance(thing.def.terrainAffordanceNeeded);
            foreach (IntVec3 cell in thing.OccupiedRect)
                if (!cell.GetAffordances(map).Contains(thing.def.terrainAffordanceNeeded))
                    map.terrainGrid.SetTerrain(cell, ground);
        }
    }
}
