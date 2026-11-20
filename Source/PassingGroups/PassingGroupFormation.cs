using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.PassingGroups;

internal static class PassingGroupFormation
{
    private const int InwardDistance = 6;

    internal static IEnumerable<IntVec3> SpawnSlots(Map map, IntVec3 center, int radius)
    {
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, useCenter: false))
            if (IsSpawnCell(map, cell) && CanReach(map, center, cell))
                yield return cell;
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

    internal static bool IsStandable(Map map, IntVec3 cell) =>
        cell.InBounds(map) && cell.Standable(map) && !cell.GetTerrain(map).dangerous;

    internal static bool CanReach(Map map, IntVec3 from, IntVec3 to) =>
        map.reachability.CanReach(from, to, PathEndMode.OnCell, TraverseMode.ByPawn, Danger.Deadly);
}
