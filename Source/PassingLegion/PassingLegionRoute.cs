using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.PassingLegion;

internal static class PassingLegionRoute
{
    private const int MaxDistance = 50;

    internal static bool HasRoute(Map map) => Find(map, firstOnly: true, out _, out _, out _);

    internal static bool TryFind(Map map, out IntVec3 entry, out IntVec3 exit, out IntVec3[] escortCells) =>
        Find(map, firstOnly: false, out entry, out exit, out escortCells);

    private static bool Find(Map map, bool firstOnly, out IntVec3 entry, out IntVec3 exit, out IntVec3[] escortCells)
    {
        entry = exit = IntVec3.Invalid;
        escortCells = null;
        if (!map.CanEverExit)
            return false;

        CellRect bounds = CellRect.WholeMap(map);
        // 取建筑占地的外包矩形，到各边的空白宽度就是这一侧最近建筑的距离。
        CellRect buildings = CellRect.Empty;
        if (!firstOnly)
        {
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                CellRect occupied = building.OccupiedRect();
                buildings = buildings.IsEmpty ? occupied : buildings.Encapsulate(occupied);
            }
        }

        Dictionary<IntVec3, int> candidates = new();
        foreach (IntVec3 cell in bounds.EdgeCells)
        {
            if (cell.Standable(map) && !cell.Fogged(map) && !cell.GetTerrain(map).dangerous
                && (map.TileInfo.AllowRoofedEdgeWalkIn || !map.roofGrid.Roofed(cell)))
                candidates[cell] = SideClearance(cell, bounds, buildings);
        }

        // 同一个边缘格可能参与多对出入口，只检查一次能否容下整队。
        Dictionary<IntVec3, bool> validEntries = new();
        bool CanEnter(IntVec3 cell)
        {
            if (validEntries.TryGetValue(cell, out bool valid))
                return valid;

            valid = PassingLegionFormation.CanEnter(map, cell);
            validEntries.Add(cell, valid);
            return valid;
        }

        int equalBest = 0;
        (int side, int distanceSquared) best = (-1, -1);
        foreach (var (from, fromClearance) in candidates)
        {
            // 裁到地图内后，半径范围里的地图边缘格都落在这个矩形的边界上。
            CellRect nearby = CellRect.CenteredOn(from, MaxDistance).ClipInsideMap(map);
            foreach (IntVec3 to in nearby.EdgeCells)
            {
                if ((to.z < from.z || (to.z == from.z && to.x <= from.x))
                    || !candidates.TryGetValue(to, out int toClearance))
                    continue;

                int distanceSquared = (to - from).LengthHorizontalSquared;
                if (distanceSquared > MaxDistance * MaxDistance)
                    continue;
                var score = (Math.Min(fromClearance, toClearance), distanceSquared);
                int comparison = score.CompareTo(best);
                if (comparison < 0 || !map.reachability.CanReach(from, to, PathEndMode.OnCell,
                    TraverseMode.ByPawn, Danger.Deadly))
                    continue;

                bool enterFrom = CanEnter(from);
                if (firstOnly && enterFrom)
                    return true;
                bool enterTo = CanEnter(to);
                if (!enterFrom && !enterTo)
                    continue;
                if (firstOnly)
                    return true;

                if (comparison > 0)
                {
                    best = score;
                    equalBest = 0;
                }
                equalBest++;
                if (Rand.Range(0, equalBest) == 0)
                {
                    bool reverse = enterTo && (!enterFrom || Rand.Bool);
                    entry = reverse ? to : from;
                    exit = reverse ? from : to;
                }
            }
        }

        if (!entry.IsValid)
            return false;

        escortCells = new IntVec3[PassingLegionFormation.EscortCount];
        PassingLegionFormation.FindSpawnSlots(map, entry, escortCells);
        return true;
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
