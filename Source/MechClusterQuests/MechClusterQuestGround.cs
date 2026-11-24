using System;
using System.Collections.Generic;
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
        int sizeX = map.Size.x;
        int sizeZ = map.Size.z;
        terrainCosts = new long[sizeX + 1, sizeZ + 1];
        // 同一张地图要为数张大蓝图选址，用矩形前缀和避免反复扫描整块地面。
        for (int x = 0; x < sizeX; x++)
        {
            for (int z = 0; z < sizeZ; z++)
            {
                IntVec3 cell = new(x, 0, z);
                terrainCosts[x + 1, z + 1] = Cost(cell) + terrainCosts[x, z + 1]
                    + terrainCosts[x + 1, z] - terrainCosts[x, z];
            }
        }
    }

    private int Cost(IntVec3 cell)
    {
        Building edifice = map.edificeGrid[cell];
        if (edifice != null && !(edifice.def.mineable && edifice.def.destroyable))
            return ProtectedCell;

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i].def.preventSkyfallersLandingOn)
                return ProtectedCell;
        }

        if (edifice != null || map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
            return 4;
        return cell.GetAffordances(map).Contains(TerrainAffordanceDefOf.Heavy) && cell.Standable(map) ? 0 : 1;
    }

    internal IntVec3 FindOffset(CellRect bounds, List<CellRect> reserved)
    {
        IntVec3 prefer = CellRect.WholeMap(map).ContractedBy(Math.Min(map.Size.x, map.Size.z) / 4).RandomCell;
        IntVec3 best = IntVec3.Invalid;
        long bestScore = long.MaxValue;
        CellRect search = CellRect.WholeMap(map).ContractedBy(GenGrid.NoBuildEdgeWidth);

        // 预先将搜索范围收缩到使平移后蓝图完全落在 search 内的精确偏移区间。
        int minOffsetX = search.minX - bounds.minX;
        int maxOffsetX = search.maxX - bounds.maxX;
        int minOffsetZ = search.minZ - bounds.minZ;
        int maxOffsetZ = search.maxZ - bounds.maxZ;
        if (minOffsetX > maxOffsetX || minOffsetZ > maxOffsetZ)
            throw new InvalidOperationException($"任务地图没有可独立布置 {bounds.Size} 集群的地块。");

        IntVec3 boundsCenter = bounds.CenterCell;
        long costWeight = map.cellIndices.NumGridCells * 2L;
        TraverseParms traverse = TraverseParms.For(TraverseMode.PassDoors);
        Reachability reachability = map.reachability;
        int reservedCount = reserved.Count;

        for (int ox = minOffsetX; ox <= maxOffsetX; ox++)
        {
            int rectMinX = bounds.minX + ox;
            int rectMaxX = bounds.maxX + ox;
            int centerX = boundsCenter.x + ox;
            int dxPrefer = centerX - prefer.x;
            int dxPreferSq = dxPrefer * dxPrefer;

            for (int oz = minOffsetZ; oz <= maxOffsetZ; oz++)
            {
                int rectMinZ = bounds.minZ + oz;
                int rectMaxZ = bounds.maxZ + oz;

                // 先执行 O(1) 前缀和开销与分数剪枝，再检查矩形重叠与可达性。
                long cost = terrainCosts[rectMaxX + 1, rectMaxZ + 1] + terrainCosts[rectMinX, rectMinZ]
                    - terrainCosts[rectMinX, rectMaxZ + 1] - terrainCosts[rectMaxX + 1, rectMinZ];
                if (cost >= ProtectedCell)
                    continue;

                int centerZ = boundsCenter.z + oz;
                int dzPrefer = centerZ - prefer.z;
                long score = cost * costWeight + (dxPreferSq + dzPrefer * dzPrefer);
                if (score >= bestScore)
                    continue;

                bool overlaps = false;
                for (int r = 0; r < reservedCount; r++)
                {
                    CellRect used = reserved[r];
                    if (rectMinX <= used.maxX && rectMaxX >= used.minX
                        && rectMinZ <= used.maxZ && rectMaxZ >= used.minZ)
                    {
                        overlaps = true;
                        break;
                    }
                }
                if (overlaps)
                    continue;

                IntVec3 center = new(centerX, 0, centerZ);
                if (!center.Standable(map) || !reachability.CanReachMapEdge(center, traverse))
                    continue;

                best = new IntVec3(ox, 0, oz);
                bestScore = score;
            }
        }

        if (!best.IsValid)
            throw new InvalidOperationException($"任务地图没有可独立布置 {bounds.Size} 集群的地块。");
        return best;
    }

    internal void Prepare(MechClusterSketch formation)
    {
        List<SketchThing> sketchThings = formation.buildingsSketch.Things;
        for (int i = 0; i < sketchThings.Count; i++)
        {
            SketchThing thing = sketchThings[i];
            foreach (IntVec3 cell in thing.OccupiedRect)
            {
                if (map.edificeGrid[cell] is { def.mineable: true } rock)
                    rock.Destroy();
                if (map.roofGrid.RoofAt(cell) == RoofDefOf.RoofRockThick)
                    map.roofGrid.SetRoof(cell, null);

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int j = things.Count - 1; j >= 0; j--)
                {
                    Thing obstacle = things[j];
                    if (obstacle is Plant && !GenConstruct.CanPlaceBlueprintOver(thing.def, obstacle.def))
                        obstacle.Destroy();
                }
            }
            if (thing.CanBuildOnTerrain(thing.pos, map))
                continue;
            TerrainDef ground = map.Biome.TerrainForAffordance(thing.def.terrainAffordanceNeeded);
            foreach (IntVec3 cell in thing.OccupiedRect)
            {
                if (!cell.GetAffordances(map).Contains(thing.def.terrainAffordanceNeeded))
                    map.terrainGrid.SetTerrain(cell, ground);
            }
        }
    }
}
