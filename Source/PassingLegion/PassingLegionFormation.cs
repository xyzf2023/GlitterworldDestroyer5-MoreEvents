using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.PassingLegion;

internal static class PassingLegionFormation
{
    internal const int EscortCount = 5;
    private const int InwardDistance = 6;
    internal const int FallbackRadius = 7;

    // 主将贴图宽六格，护卫在入场时分布于其外圈。
    private static readonly IntVec3[] offsets =
    [
        new(0, 0, 5), new(5, 0, 2), new(3, 0, -4), new(-3, 0, -4), new(-5, 0, 2)
    ];

    internal static bool CanEnter(Map map, IntVec3 center)
    {
        if (!IsSpawnCell(map, center))
            return false;
        int count = 0;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, FallbackRadius, useCenter: false))
        {
            if (!IsSpawnCell(map, cell) || !CanReach(map, center, cell))
                continue;
            if (++count == EscortCount)
                return true;
        }
        return false;
    }

    internal static void FindSpawnSlots(Map map, IntVec3 center, IntVec3[] slots)
    {
        bool CanUse(IntVec3 cell) =>
            IsSpawnCell(map, cell) && CanReach(map, center, cell);

        bool needsFallback = false;
        for (int i = 0; i < EscortCount; i++)
        {
            IntVec3 preferred = center + offsets[i];
            slots[i] = CanUse(preferred) ? preferred : IntVec3.Invalid;
            needsFallback |= !slots[i].IsValid;
        }

        if (!needsFallback)
            return;

        // 先保住正常站位，再将被墙体和地图边界挤掉的槽位移到最近的剩余格子。
        List<IntVec3> alternatives = new();
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, FallbackRadius, useCenter: false))
        {
            if (Array.IndexOf(slots, cell) < 0 && CanUse(cell))
                alternatives.Add(cell);
        }

        for (int i = 0; i < EscortCount && alternatives.Count > 0; i++)
        {
            if (slots[i].IsValid)
                continue;

            IntVec3 preferred = center + offsets[i];
            int nearestIndex = 0;
            (int crowding, int distance) best = (int.MaxValue, int.MaxValue);
            for (int j = 0; j < alternatives.Count; j++)
            {
                IntVec3 cell = alternatives[j];
                // 空间允许时，替代位置也要避开主将贴图，并与已就位的盾蟹留出间隔。
                int crowding = Math.Max(0, 16 - cell.DistanceToSquared(center));
                foreach (IntVec3 other in slots)
                    if (other.IsValid)
                        crowding += Math.Max(0, 9 - cell.DistanceToSquared(other));
                var score = (crowding, cell.DistanceToSquared(preferred));
                if (score.CompareTo(best) < 0)
                {
                    nearestIndex = j;
                    best = score;
                }
            }

            slots[i] = alternatives[nearestIndex];
            alternatives.RemoveAt(nearestIndex);
        }
    }

    internal static IntVec3 InwardWaypoint(Map map, IntVec3 edge)
    {
        CellRect bounds = CellRect.WholeMap(map);
        int insetX = Math.Min(InwardDistance, (bounds.maxX - bounds.minX) / 2);
        int insetZ = Math.Min(InwardDistance, (bounds.maxZ - bounds.minZ) / 2);
        IntVec3 preferred = new(
            Math.Clamp(edge.x, bounds.minX + insetX, bounds.maxX - insetX),
            edge.y,
            Math.Clamp(edge.z, bounds.minZ + insetZ, bounds.maxZ - insetZ));

        foreach (IntVec3 cell in GenRadial.RadialCellsAround(preferred, InwardDistance, useCenter: true))
        {
            if (IsStandable(map, cell) && !cell.OnEdge(map) && CanReach(map, edge, cell))
                return cell;
        }

        return edge;
    }

    internal static bool IsSpawnCell(Map map, IntVec3 cell) =>
        IsStandable(map, cell) && !cell.Fogged(map) && cell.GetFirstPawn(map) == null &&
        (!cell.OnEdge(map) || map.TileInfo.AllowRoofedEdgeWalkIn || !map.roofGrid.Roofed(cell));

    private static bool IsStandable(Map map, IntVec3 cell) =>
        cell.InBounds(map) && cell.Standable(map) && !cell.GetTerrain(map).dangerous;

    private static bool CanReach(Map map, IntVec3 from, IntVec3 to) =>
        map.reachability.CanReach(from, to, PathEndMode.OnCell, TraverseMode.ByPawn, Danger.Deadly);
}
