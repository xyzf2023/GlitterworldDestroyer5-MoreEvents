using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.PassingGroups;

internal static class PassingGroupRoute
{
    private const int MaxDistance = 50;
    private const int MaxDistanceSquared = MaxDistance * MaxDistance;

    private readonly record struct PerimeterCell(IntVec3 Cell, int Clearance, int PerimeterIndex);

    internal static bool Find(Map map, Func<IntVec3, bool> fitsEntry, bool firstOnly, out IntVec3 entry, out IntVec3 exit)
    {
        entry = exit = IntVec3.Invalid;
        if (!map.CanEverExit)
            return false;

        CellRect bounds = CellRect.WholeMap(map);
        // 取建筑占地的外包矩形，到各边的空白宽度就是这一侧最近建筑的距离。
        CellRect buildings = CellRect.Empty;
        if (!firstOnly)
        {
            List<Building> colonistBuildings = map.listerBuildings.allBuildingsColonist;
            for (int i = 0; i < colonistBuildings.Count; i++)
            {
                CellRect occupied = colonistBuildings[i].OccupiedRect();
                buildings = buildings.IsEmpty ? occupied : buildings.Encapsulate(occupied);
            }
        }

        // 按顺时针顺序收集所有合法地图边缘格；任意距离 <= MaxDistance 的边缘点对在周长上的索引差必 <= 2 * MaxDistance。
        int perimeterLength = 2 * (bounds.Width + bounds.Height) - 4;
        List<PerimeterCell> candidates = new(Math.Min(perimeterLength, 1024));
        bool allowRoofed = map.TileInfo.AllowRoofedEdgeWalkIn;
        RoofGrid roofGrid = map.roofGrid;
        int perimeterIdx = 0;

        void TryAddEdgeCell(int x, int z)
        {
            int idx = perimeterIdx++;
            IntVec3 cell = new(x, 0, z);
            if (cell.Standable(map) && !cell.Fogged(map) && !cell.GetTerrain(map).dangerous
                && (allowRoofed || !roofGrid.Roofed(cell)))
            {
                candidates.Add(new PerimeterCell(cell, SideClearance(cell, bounds, buildings), idx));
            }
        }

        // 底边（左→右，不含右下角）
        for (int x = bounds.minX; x < bounds.maxX; x++) TryAddEdgeCell(x, bounds.minZ);
        // 右边（下→上，不含右上角）
        for (int z = bounds.minZ; z < bounds.maxZ; z++) TryAddEdgeCell(bounds.maxX, z);
        // 顶边（右→左，不含左上角）
        for (int x = bounds.maxX; x > bounds.minX; x--) TryAddEdgeCell(x, bounds.maxZ);
        // 左边（上→下，不含左下角）
        for (int z = bounds.maxZ; z > bounds.minZ; z--) TryAddEdgeCell(bounds.minX, z);

        int count = candidates.Count;
        if (count < 2)
            return false;

        // 0 = 未检, 1 = 有效, -1 = 无效；按候选数组下标直接缓存，避免哈希表开销。
        sbyte[] validEntryCache = new sbyte[count];
        bool CanEnter(int index)
        {
            sbyte cached = validEntryCache[index];
            if (cached != 0)
                return cached > 0;

            IntVec3 cell = candidates[index].Cell;
            bool valid = PassingGroupFormation.IsSpawnCell(map, cell) && fitsEntry(cell);
            validEntryCache[index] = valid ? (sbyte)1 : (sbyte)-1;
            return valid;
        }

        // 顺时针走最多 MaxDistance * 2 的周长跨度，即可覆盖直线距离 <= MaxDistance（含拐角 L1 <= 2*MaxDistance）的所有点对。
        int maxPerimeterSpan = Math.Min(MaxDistance * 2, perimeterLength / 2);
        int equalBest = 0;
        int bestSide = -1;
        int bestDistSq = -1;

        for (int i = 0; i < count; i++)
        {
            PerimeterCell from = candidates[i];
            int fromPos = from.PerimeterIndex;

            // 沿顺时针窗口向后扫描，天然每对只访问一次（除非周长恰好被平分，用索引次序兜底）。
            for (int step = 1; step < count; step++)
            {
                int j = i + step;
                bool wrapped = j >= count;
                if (wrapped)
                    j -= count;

                PerimeterCell to = candidates[j];
                int span = wrapped
                    ? (perimeterLength - fromPos + to.PerimeterIndex)
                    : (to.PerimeterIndex - fromPos);
                if (span > maxPerimeterSpan)
                    break;
                // 周长正好对半平分时只取 i < j 一侧，避免重复评估同一对。
                if (span * 2 == perimeterLength && i > j)
                    continue;

                int dx = to.Cell.x - from.Cell.x;
                int dz = to.Cell.z - from.Cell.z;
                int distanceSquared = dx * dx + dz * dz;
                if (distanceSquared > MaxDistanceSquared)
                    continue;

                int side = Math.Min(from.Clearance, to.Clearance);
                if (!firstOnly && (side < bestSide || (side == bestSide && distanceSquared < bestDistSq)))
                    continue;

                if (!map.reachability.CanReach(from.Cell, to.Cell, PathEndMode.OnCell,
                    TraverseMode.ByPawn, Danger.Deadly))
                    continue;

                bool enterFrom = CanEnter(i);
                if (firstOnly && enterFrom)
                    return true;
                bool enterTo = CanEnter(j);
                if (!enterFrom && !enterTo)
                    continue;
                if (firstOnly)
                    return true;

                if (side > bestSide || (side == bestSide && distanceSquared > bestDistSq))
                {
                    bestSide = side;
                    bestDistSq = distanceSquared;
                    equalBest = 0;
                }
                equalBest++;
                if (Rand.Range(0, equalBest) == 0)
                {
                    bool reverse = enterTo && (!enterFrom || Rand.Bool);
                    entry = reverse ? to.Cell : from.Cell;
                    exit = reverse ? from.Cell : to.Cell;
                }
            }
        }

        return entry.IsValid;
    }

    private static int SideClearance(IntVec3 cell, CellRect bounds, CellRect buildings)
    {
        if (buildings.IsEmpty)
            return 0;
        int clearance = 0;
        if (cell.x == bounds.minX) clearance = buildings.minX - bounds.minX;
        if (cell.x == bounds.maxX) clearance = Math.Max(clearance, bounds.maxX - buildings.maxX);
        if (cell.z == bounds.minZ) clearance = Math.Max(clearance, buildings.minZ - bounds.minZ);
        if (cell.z == bounds.maxZ) clearance = Math.Max(clearance, bounds.maxZ - buildings.maxZ);
        return clearance;
    }
}
