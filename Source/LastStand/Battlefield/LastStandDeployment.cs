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
        var ordered = squads.SelectMany(squad => squad.OrderByDescending(LastStandBattlefield.IsStanding))
            .Select(pawn => (Pawn: pawn, Melee: LastStandForces.IsMelee(pawn)))
            .OrderByDescending(entry => entry.Melee).ToList();
        if (ordered.Count(entry => LastStandBattlefield.IsStanding(entry.Pawn)) < 2)
            return false;

        ClearCenter(map, ordered.Count);
        int meleeCount = ordered.Count(entry => entry.Melee);
        HashSet<(int, int)> checkedPatches = new();
        foreach (IntVec3 center in GenRadial.RadialCellsAround(map.Center, 35f, useCenter: true))
        {
            if (!CanPlace(map, center) || !map.reachability.CanReachMapEdge(center, OpenPath) ||
                GenAdj.CardinalDirections.Count(direction => CanPlace(map, center + direction)) < 3 ||
                !checkedPatches.Add((center.x / 6, center.z / 6)))
                continue;

            for (int spacing = 2; spacing >= 1; spacing--)
            {
                if (!TryGetRingCells(map, center, ordered.Count, meleeCount, spacing, out List<IntVec3> ring))
                    continue;

                List<Entry> raiders = ring.Select((cell, index) => new Entry(ordered[index].Pawn, cell)).ToList();
                if (TryPlaceDefenders(map, center, raiders, out opening))
                    return true;
            }
        }
        return false;
    }

    private static void ClearCenter(Map map, int raiderCount)
    {
        // 常规包围圈每台占用约四格，另留四格给内外圈间距和守军的起始站位。
        float radius = Math.Min(LayoutRadius, MathF.Ceiling(MathF.Sqrt(4f * raiderCount / MathF.PI)) + 4f);
        var cells = GenRadial.RadialCellsAround(map.Center, radius, useCenter: true)
            .Where(cell => cell.InBounds(map)).ToList();
        var blockers = cells.SelectMany(cell => cell.GetThingList(map)).OfType<Building>()
            .Where(building => building.def.passability == Traversability.Impassable).Distinct().ToList();
        if (blockers.Count == 0)
            return;

        // 地图布景直接退场。保留附着装饰与原屋顶，不触发采矿产物或拆墙连锁反应。
        foreach (Building blocker in blockers)
            blocker.DeSpawn(DestroyMode.WillReplace);

        // 此时原版初始迷雾已生成，只揭开清场范围内已连通地图边缘的可行走格。
        foreach (IntVec3 cell in cells)
            if (cell.Fogged(map) && cell.Walkable(map) && map.reachability.CanReachMapEdge(cell, OpenPath))
                map.fogGrid.Unfog(cell);
    }

    private static bool TryGetRingCells(Map map, IntVec3 center, int count, int meleeCount, int spacing,
        out List<IntVec3> ring)
    {
        ring = new List<IntVec3>(count);
        float rangedStart = 0f;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, LayoutRadius, useCenter: false))
        {
            IntVec3 offset = cell - center;
            if (!CanPlace(map, cell))
                continue;

            if (ring.Count > 0)
            {
                // 地形宽松时用相间两格的网点，逼仄时保留棋盘状空格作为通道。
                bool onGrid = spacing == 2 ? ((offset.x | offset.z) & 1) == 0 : ((offset.x + offset.z) & 1) == 0;
                if (!onGrid || offset.LengthHorizontalSquared < rangedStart * rangedStart)
                    continue;
            }

            if (!HasOpenPath(map, center, cell))
                continue;

            ring.Add(cell);
            if (ring.Count == meleeCount && meleeCount < count)
                rangedStart = offset.LengthHorizontal + 2f;
            if (ring.Count == count)
                return true;
        }
        return false;
    }

    private static bool TryPlaceDefenders(Map map, IntVec3 center, List<Entry> raiders, out Opening opening)
    {
        opening = null;
        HashSet<IntVec3> occupied = raiders.Select(entry => entry.Cell).ToHashSet();
        List<Entry> active = raiders.Where(entry => LastStandBattlefield.IsStanding(entry.Pawn)).ToList();
        foreach (Entry melee in active)
        {
            IntVec3 scyther = IntVec3.Invalid;
            int closestScyther = int.MaxValue;
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                IntVec3 cell = melee.Cell + direction;
                int distance = (cell - center).LengthHorizontalSquared;
                if (distance >= closestScyther || occupied.Contains(cell) || !CanPlace(map, cell) || !HasOpenPath(map, cell, center))
                    continue;
                scyther = cell;
                closestScyther = distance;
            }
            if (!scyther.IsValid)
                continue;

            foreach (Entry ranged in active)
            {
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
        CellRect bounds = CellRect.WholeMap(map);
        List<(IntVec3 Cell, Rot4 Side)> entries;
        Rand.PushState(Gen.HashCombineInt(seed, wave));
        try
        {
            entries = Sides.SelectMany(side => bounds.GetEdgeCells(side)
                    .Where(cell => CanPlace(map, cell) && (map.TileInfo.AllowRoofedEdgeWalkIn || !cell.Roofed(map)) &&
                        HasOpenPath(map, cell, focus))
                    .Select(cell => (Cell: cell, Side: side)))
                .DistinctBy(entry => entry.Cell).InRandomOrder().ToList();
        }
        finally
        {
            Rand.PopState();
        }

        HashSet<IntVec3> occupied = new();
        HashSet<Rot4> usedSides = new();
        List<IntVec3> origins = new();
        foreach (List<Pawn> squad in squads)
        {
            bool planned = false;
            // 优先找尚未派队的一侧。同一侧需要多队时，保持不同的入口。
            foreach (var entry in entries.OrderBy(entry => usedSides.Contains(entry.Side))
                         .ThenByDescending(entry => origins.Count == 0 ? 0 : origins.Min(origin => (entry.Cell - origin).LengthHorizontalSquared)))
            {
                if (occupied.Contains(entry.Cell) || origins.Any(origin => entry.Cell.InHorDistOf(origin, 8f)))
                    continue;

                float radius = Math.Clamp(MathF.Sqrt(squad.Count) * 1.7f + 3f, 6f, LayoutRadius);
                List<IntVec3> slots = GenRadial.RadialCellsAround(entry.Cell, radius, useCenter: true)
                    .Where(cell => !occupied.Contains(cell) && CanPlace(map, cell) && HasOpenPath(map, cell, focus))
                    .Take(squad.Count).ToList();
                if (slots.Count != squad.Count)
                    continue;

                for (int i = 0; i < slots.Count; i++)
                {
                    occupied.Add(slots[i]);
                    raiders.Add(new Entry(squad[i], slots[i]));
                }
                usedSides.Add(entry.Side);
                origins.Add(entry.Cell);
                planned = true;
                break;
            }
            if (!planned)
                return false;
        }
        return true;
    }

    internal static bool TryPlanRealtimeDefenders(Map map, ThingDef scyther, ThingDef lancer, out IntVec3 center,
        out IntVec3 lancerCell)
    {
        center = lancerCell = IntVec3.Invalid;
        List<IntVec3> cells = map.AllCells.Where(cell => CanPlace(map, cell))
            .OrderBy(cell => (cell - map.Center).LengthHorizontalSquared).ToList();
        foreach (IntVec3 cell in cells)
        {
            if (!CanSpawnRealtime(map, cell, scyther, cell) || !map.reachability.CanReachMapEdge(cell, OpenPath))
                continue;

            foreach (IntVec3 other in cells)
            {
                if (other == cell || !CanSpawnRealtime(map, other, lancer, cell) || !HasOpenPath(map, other, cell))
                    continue;
                center = cell;
                lancerCell = other;
                return true;
            }
        }
        return false;
    }

    internal static IEnumerable<Edge> RealtimeEdges(Map map, Edge? lane = null, int radius = 0)
    {
        CellRect bounds = CellRect.WholeMap(map);
        bool allowRoofed = map.TileInfo.AllowRoofedEdgeWalkIn;
        if (lane is Edge preferred)
        {
            CellRect range = CellRect.CenteredOn(preferred.Cell, radius).ClipInsideMap(map);
            return OnSide(range, preferred.Side);
        }

        return Sides.SelectMany(direction => OnSide(bounds, direction)).DistinctBy(edge => edge.Cell);

        IEnumerable<Edge> OnSide(CellRect range, Rot4 direction)
        {
            foreach (IntVec3 cell in range.GetEdgeCells(direction))
            {
                IntVec3 inward = cell - direction.FacingCell;
                if (cell.Standable(map) && !cell.Fogged(map) &&
                    (allowRoofed || !cell.Roofed(map)) &&
                    inward.InBounds(map) && inward.Standable(map))
                    yield return new Edge(cell, direction);
            }
        }
    }

    internal static bool CanSpawnRealtime(Map map, IntVec3 cell, ThingDef race, IntVec3 lookAt)
    {
        CellRect footprint = GenAdj.OccupiedRect(cell, Facing(cell, lookAt), race.Size);
        return footprint.InBounds(map) && footprint.All(slot => CanPlace(map, slot) &&
            !slot.GetThingList(map).Any(thing => GenSpawn.SpawningWipes(race, thing.def)));
    }

    internal static Rot4 Facing(IntVec3 cell, IntVec3 lookAt) =>
        cell == lookAt ? Rot4.South : Rot4.FromAngleFlat((lookAt - cell).AngleFlat);

    internal static bool HasOpenPath(Map map, IntVec3 from, IntVec3 to) =>
        map.reachability.CanReach(from, to, PathEndMode.OnCell, OpenPath);

    private static bool CanPlace(Map map, IntVec3 cell) => cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map) &&
        cell.GetFirstPawn(map) == null && cell.GetFirstThing<Fire>(map) == null;
}
