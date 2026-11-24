using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandDeployment
{
    private const float LayoutRadius = 68f;
    private static readonly TraverseParms OpenPath = TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly);
    private static readonly Rot4[] Sides = [Rot4.North, Rot4.East, Rot4.South, Rot4.West];

    internal readonly record struct Entry(Pawn Pawn, IntVec3 Cell);

    internal readonly record struct Edge(IntVec3 Cell, Rot4 Side);

    internal sealed record Opening(IntVec3 Center, IntVec3 ScytherCell, IntVec3 LancerCell,
        Entry MeleeTarget, Entry RangedTarget, List<Entry> Raiders);

    internal static bool TryPlanOpening(Map map, List<List<Pawn>> squads, out Opening opening)
    {
        opening = null;
        // 同类机体按队伍抵达顺序占用从内向外的格子，活跃单位在同队内优先靠近。
        var ordered = new List<(Pawn Pawn, bool Melee)>();
        int standingCount = 0;
        int meleeCount = 0;
        foreach (List<Pawn> squad in squads)
        {
            foreach (Pawn pawn in squad.OrderByDescending(LastStandBattlefield.IsStanding))
            {
                bool melee = LastStandForces.IsMelee(pawn);
                if (LastStandBattlefield.IsStanding(pawn))
                    standingCount++;
                if (melee)
                    meleeCount++;
                ordered.Add((pawn, melee));
            }
        }
        if (standingCount < 2)
            return false;

        ordered = ordered.OrderByDescending(entry => entry.Melee).ToList();
        ClearCenter(map, ordered.Count);
        HashSet<(int, int)> checkedPatches = new();
        foreach (IntVec3 center in GenRadial.RadialCellsAround(map.Center, 35f, useCenter: true))
        {
            (int, int) patch = (center.x / 6, center.z / 6);
            if (checkedPatches.Contains(patch) || !CanPlace(map, center) || !HasAtLeastThreeOpenNeighbors(map, center) ||
                !map.reachability.CanReachMapEdge(center, OpenPath))
                continue;
            checkedPatches.Add(patch);

            for (int spacing = 2; spacing >= 1; spacing--)
            {
                if (!TryGetRingCells(map, center, ordered.Count, meleeCount, spacing, out List<IntVec3> ring))
                    continue;

                List<Entry> raiders = new(ring.Count);
                for (int i = 0; i < ring.Count; i++)
                    raiders.Add(new Entry(ordered[i].Pawn, ring[i]));
                if (TryPlaceDefenders(map, center, raiders, out opening))
                    return true;
            }
        }
        return false;
    }

    private static bool HasAtLeastThreeOpenNeighbors(Map map, IntVec3 center)
    {
        int open = 0;
        for (int i = 0; i < 4; i++)
        {
            if (CanPlace(map, center + GenAdj.CardinalDirections[i]))
                open++;
        }
        return open >= 3;
    }

    private static void ClearCenter(Map map, int raiderCount)
    {
        // 常规包围圈每台占用约四格，另留四格给内外圈间距和守军的起始站位。
        float radius = Math.Min(LayoutRadius, MathF.Ceiling(MathF.Sqrt(4f * raiderCount / MathF.PI)) + 4f);
        int cellCount = GenRadial.NumCellsInRadius(radius);
        List<IntVec3> cells = new(cellCount);
        HashSet<Building> blockers = new();
        IntVec3 mapCenter = map.Center;
        for (int i = 0; i < cellCount; i++)
        {
            IntVec3 cell = mapCenter + GenRadial.RadialPattern[i];
            if (!cell.InBounds(map))
                continue;
            cells.Add(cell);
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int t = 0; t < things.Count; t++)
            {
                if (things[t] is Building building && building.def.passability == Traversability.Impassable)
                    blockers.Add(building);
            }
        }
        if (blockers.Count == 0)
            return;

        // 地图布景直接退场。保留附着装饰与原屋顶，不触发采矿产物或拆墙连锁反应。
        foreach (Building blocker in blockers)
            blocker.DeSpawn(DestroyMode.WillReplace);

        // 此时原版初始迷雾已生成，只揭开清场范围内已连通地图边缘的可行走格。
        for (int i = 0; i < cells.Count; i++)
        {
            IntVec3 cell = cells[i];
            if (cell.Fogged(map) && cell.Walkable(map) && map.reachability.CanReachMapEdge(cell, OpenPath))
                map.fogGrid.Unfog(cell);
        }
    }

    private static bool TryGetRingCells(Map map, IntVec3 center, int count, int meleeCount, int spacing,
        out List<IntVec3> ring)
    {
        ring = new List<IntVec3>(count);
        float rangedStartSq = 0f;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, LayoutRadius, useCenter: false))
        {
            IntVec3 offset = cell - center;
            if (ring.Count > 0)
            {
                // 先执行廉价网点与距离平方剪枝，再检查地图格和连通性。
                bool onGrid = spacing == 2 ? ((offset.x | offset.z) & 1) == 0 : ((offset.x + offset.z) & 1) == 0;
                if (!onGrid || offset.LengthHorizontalSquared < rangedStartSq)
                    continue;
            }

            if (!CanPlace(map, cell) || !HasOpenPath(map, center, cell))
                continue;

            ring.Add(cell);
            if (ring.Count == meleeCount && meleeCount < count)
            {
                float rangedStart = offset.LengthHorizontal + 2f;
                rangedStartSq = rangedStart * rangedStart;
            }
            if (ring.Count == count)
                return true;
        }
        return false;
    }

    private static bool TryPlaceDefenders(Map map, IntVec3 center, List<Entry> raiders, out Opening opening)
    {
        opening = null;
        HashSet<IntVec3> occupied = new(raiders.Count);
        List<Entry> active = new(raiders.Count);
        for (int i = 0; i < raiders.Count; i++)
        {
            Entry entry = raiders[i];
            occupied.Add(entry.Cell);
            if (LastStandBattlefield.IsStanding(entry.Pawn))
                active.Add(entry);
        }
        for (int m = 0; m < active.Count; m++)
        {
            Entry melee = active[m];
            IntVec3 scyther = IntVec3.Invalid;
            int closestScyther = int.MaxValue;
            for (int d = 0; d < 4; d++)
            {
                IntVec3 cell = melee.Cell + GenAdj.CardinalDirections[d];
                int distance = (cell - center).LengthHorizontalSquared;
                if (distance >= closestScyther || occupied.Contains(cell) || !CanPlace(map, cell) || !HasOpenPath(map, cell, center))
                    continue;
                scyther = cell;
                closestScyther = distance;
            }
            if (!scyther.IsValid)
                continue;

            for (int r = 0; r < active.Count; r++)
            {
                Entry ranged = active[r];
                if (ranged.Pawn == melee.Pawn)
                    continue;

                IntVec3 lancer = IntVec3.Invalid;
                int closestLancer = int.MaxValue;
                // 静螳有独立的目标和四格以上的射线，避免和飞螳的第一击互相打断。
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(ranged.Cell, 4f, 10f))
                {
                    int distance = (cell - center).LengthHorizontalSquared;
                    if (distance >= closestLancer || cell == scyther || occupied.Contains(cell) ||
                        !CanPlace(map, cell) || !GenSight.LineOfSight(cell, ranged.Cell, map) || !HasOpenPath(map, cell, center))
                        continue;
                    lancer = cell;
                    closestLancer = distance;
                }
                if (!lancer.IsValid)
                    continue;

                opening = new Opening(center, scyther, lancer, melee, ranged, raiders);
                return true;
            }
        }
        return false;
    }

    internal static bool TryPlanEdge(Map map, int seed, int wave, IntVec3 focus, List<List<Pawn>> squads,
        out List<Entry> raiders)
    {
        raiders = new List<Entry>();
        bool allowRoofed = map.TileInfo.AllowRoofedEdgeWalkIn;
        List<Edge> entries = new(2 * (map.Size.x + map.Size.z));
        CollectMapPerimeterEdges(map, allowRoofed, entries, requireInwardStandable: false);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            IntVec3 cell = entries[i].Cell;
            if (!CanPlace(map, cell) || !HasOpenPath(map, cell, focus))
                entries.RemoveAt(i);
        }

        Rand.PushState(Gen.HashCombineInt(seed, wave));
        try
        {
            entries.Shuffle();
        }
        finally
        {
            Rand.PopState();
        }

        HashSet<IntVec3> occupied = new();
        bool[] usedSides = new bool[4];
        List<IntVec3> origins = new();
        List<Edge> ordered = new(entries.Count);
        foreach (List<Pawn> squad in squads)
        {
            List<Edge> candidates;
            if (origins.Count == 0)
            {
                candidates = entries;
            }
            else
            {
                ordered.Clear();
                ordered.AddRange(entries);
                ordered.Sort((a, b) =>
                {
                    int cmp = usedSides[a.Side.AsInt].CompareTo(usedSides[b.Side.AsInt]);
                    if (cmp != 0)
                        return cmp;
                    return MinDistanceSquared(b.Cell, origins).CompareTo(MinDistanceSquared(a.Cell, origins));
                });
                candidates = ordered;
            }

            bool planned = false;
            List<IntVec3> slots = new(squad.Count);
            for (int c = 0; c < candidates.Count; c++)
            {
                Edge entry = candidates[c];
                if (occupied.Contains(entry.Cell) || TooCloseToOrigins(entry.Cell, origins, 64))
                    continue;

                float radius = Math.Clamp(MathF.Sqrt(squad.Count) * 1.7f + 3f, 6f, LayoutRadius);
                slots.Clear();
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(entry.Cell, radius, useCenter: true))
                {
                    if (!occupied.Contains(cell) && CanPlace(map, cell) && HasOpenPath(map, cell, focus))
                    {
                        slots.Add(cell);
                        if (slots.Count == squad.Count)
                            break;
                    }
                }
                if (slots.Count != squad.Count)
                    continue;

                for (int i = 0; i < slots.Count; i++)
                {
                    occupied.Add(slots[i]);
                    raiders.Add(new Entry(squad[i], slots[i]));
                }
                usedSides[entry.Side.AsInt] = true;
                origins.Add(entry.Cell);
                planned = true;
                break;
            }
            if (!planned)
                return false;
        }
        return true;
    }

    private static int MinDistanceSquared(IntVec3 cell, List<IntVec3> origins)
    {
        int min = int.MaxValue;
        for (int i = 0; i < origins.Count; i++)
        {
            int dist = (cell - origins[i]).LengthHorizontalSquared;
            if (dist < min)
                min = dist;
        }
        return min;
    }

    private static bool TooCloseToOrigins(IntVec3 cell, List<IntVec3> origins, int minDistSq)
    {
        for (int i = 0; i < origins.Count; i++)
        {
            if ((cell - origins[i]).LengthHorizontalSquared <= minDistSq)
                return true;
        }
        return false;
    }

    internal static bool TryPlanRealtimeDefenders(Map map, ThingDef scyther, ThingDef lancer, out IntVec3 center,
        out IntVec3 lancerCell)
    {
        center = lancerCell = IntVec3.Invalid;
        IntVec3 mapCenter = map.Center;

        // 优先在地图中心向外径向懒扫描，常规地形只需检查数个格子即可命中，避免全图排序。
        if (TryFindRealtimeDefenderPair(map, GenRadial.RadialCellsAround(mapCenter, LayoutRadius, useCenter: true),
                scyther, lancer, out center, out lancerCell))
            return true;

        // 中心大面积封山时再回退至整张地图按距中心由近及远扫描。
        List<IntVec3> fallback = new();
        foreach (IntVec3 cell in map.AllCells)
        {
            if (CanPlace(map, cell))
                fallback.Add(cell);
        }
        fallback.Sort((a, b) => (a - mapCenter).LengthHorizontalSquared.CompareTo((b - mapCenter).LengthHorizontalSquared));
        return TryFindRealtimeDefenderPair(map, fallback, scyther, lancer, out center, out lancerCell);
    }

    private static bool TryFindRealtimeDefenderPair(Map map, IEnumerable<IntVec3> primaryCandidates,
        ThingDef scyther, ThingDef lancer, out IntVec3 center, out IntVec3 lancerCell)
    {
        center = lancerCell = IntVec3.Invalid;
        foreach (IntVec3 cell in primaryCandidates)
        {
            if (!CanSpawnRealtime(map, cell, scyther, cell) || !map.reachability.CanReachMapEdge(cell, OpenPath))
                continue;

            foreach (IntVec3 other in GenRadial.RadialCellsAround(cell, 24f, useCenter: false))
            {
                if (CanSpawnRealtime(map, other, lancer, cell) && HasOpenPath(map, other, cell))
                {
                    center = cell;
                    lancerCell = other;
                    return true;
                }
            }

            // 附近 24 格全被阻隔时兜底检查全图互通格。
            IntVec3 bestOther = IntVec3.Invalid;
            int bestDistSq = int.MaxValue;
            foreach (IntVec3 other in map.AllCells)
            {
                if (other == cell)
                    continue;
                int distSq = (other - map.Center).LengthHorizontalSquared;
                if (distSq >= bestDistSq)
                    continue;
                if (CanSpawnRealtime(map, other, lancer, cell) && HasOpenPath(map, other, cell))
                {
                    bestOther = other;
                    bestDistSq = distSq;
                }
            }
            if (bestOther.IsValid)
            {
                center = cell;
                lancerCell = bestOther;
                return true;
            }
        }
        return false;
    }

    internal static void FillRealtimeEdges(Map map, List<Edge> result)
    {
        result.Clear();
        CollectMapPerimeterEdges(map, map.TileInfo.AllowRoofedEdgeWalkIn, result, requireInwardStandable: true);
    }

    internal static bool IsValidRealtimeEdge(Map map, IntVec3 cell, Rot4 side, bool allowRoofed)
    {
        if (!cell.InBounds(map) || !cell.Standable(map) || cell.Fogged(map) || (!allowRoofed && cell.Roofed(map)))
            return false;
        IntVec3 inward = cell - side.FacingCell;
        return inward.InBounds(map) && inward.Standable(map);
    }

    // 枚举四条地图边缘：南北两面含四角，东西两面跳过四角，零 HashSet 分配去重。
    private static void CollectMapPerimeterEdges(Map map, bool allowRoofed, List<Edge> result, bool requireInwardStandable)
    {
        int maxX = map.Size.x - 1;
        int maxZ = map.Size.z - 1;

        for (int x = 0; x <= maxX; x++)
        {
            TryAdd(new IntVec3(x, 0, maxZ), Rot4.North);
            TryAdd(new IntVec3(x, 0, 0), Rot4.South);
        }
        for (int z = 1; z < maxZ; z++)
        {
            TryAdd(new IntVec3(maxX, 0, z), Rot4.East);
            TryAdd(new IntVec3(0, 0, z), Rot4.West);
        }

        void TryAdd(IntVec3 cell, Rot4 side)
        {
            if (requireInwardStandable)
            {
                if (IsValidRealtimeEdge(map, cell, side, allowRoofed))
                    result.Add(new Edge(cell, side));
            }
            else if (cell.Standable(map) && !cell.Fogged(map) && (allowRoofed || !cell.Roofed(map)))
            {
                result.Add(new Edge(cell, side));
            }
        }
    }

    internal static bool CanSpawnRealtime(Map map, IntVec3 cell, ThingDef race, IntVec3 lookAt)
    {
        IntVec2 size = race.Size;
        if (size == IntVec2.One)
            return CanSpawnAtSingleCell(map, cell, race);

        CellRect footprint = GenAdj.OccupiedRect(cell, Facing(cell, lookAt), size);
        if (!footprint.InBounds(map))
            return false;
        for (int z = footprint.minZ; z <= footprint.maxZ; z++)
        {
            for (int x = footprint.minX; x <= footprint.maxX; x++)
            {
                if (!CanSpawnAtSingleCellFast(map, new IntVec3(x, 0, z), race))
                    return false;
            }
        }
        return true;
    }

    private static bool CanSpawnAtSingleCell(Map map, IntVec3 cell, ThingDef race) =>
        cell.InBounds(map) && CanSpawnAtSingleCellFast(map, cell, race);

    private static bool CanSpawnAtSingleCellFast(Map map, IntVec3 cell, ThingDef race)
    {
        if (!cell.Standable(map) || cell.Fogged(map))
            return false;

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
            if (thing is Pawn or Fire || GenSpawn.SpawningWipes(race, thing.def))
                return false;
        }
        return true;
    }

    internal static Rot4 Facing(IntVec3 cell, IntVec3 lookAt) =>
        cell == lookAt ? Rot4.South : Rot4.FromAngleFlat((lookAt - cell).AngleFlat);

    internal static bool HasOpenPath(Map map, IntVec3 from, IntVec3 to) =>
        map.reachability.CanReach(from, to, PathEndMode.OnCell, OpenPath);

    private static bool CanPlace(Map map, IntVec3 cell)
    {
        if (!cell.InBounds(map) || !cell.Standable(map) || cell.Fogged(map))
            return false;

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is Pawn or Fire)
                return false;
        }
        return true;
    }
}
