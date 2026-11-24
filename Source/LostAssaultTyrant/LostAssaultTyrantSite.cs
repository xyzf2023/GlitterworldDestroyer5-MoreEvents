using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

internal static class LostAssaultTyrantSite
{
    internal static bool HasDestination(Map map)
    {
        if (map == null || map.Size.x <= 0 || map.Size.z <= 0)
        {
            return false;
        }

        map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
        IReadOnlyList<Room> rooms = map.regionGrid.AllRooms;
        for (int i = 0; i < rooms.Count; i++)
        {
            Room room = rooms[i];
            if (!IsValidRoom(room))
            {
                continue;
            }

            foreach (IntVec3 cell in room.Cells)
            {
                if (IsValidDestination(cell, map))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool TryFind(Map map, out IntVec3 start, out IntVec3 destination)
    {
        start = IntVec3.Invalid;
        destination = IntVec3.Invalid;
        if (map == null || map.Size.x <= 0 || map.Size.z <= 0)
        {
            return false;
        }

        map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
        IReadOnlyList<Room> rooms = map.regionGrid.AllRooms;
        float bestWealth = float.MinValue;
        for (int i = 0; i < rooms.Count; i++)
        {
            Room room = rooms[i];
            if (!IsValidRoom(room))
            {
                continue;
            }

            // 先用原版带缓存的房间财富统计剪枝，跳过财富低于当前最优房间的全部格子扫描。
            float wealth = room.GetStat(RoomStatDefOf.Wealth);
            if (wealth <= bestWealth)
            {
                continue;
            }

            IntVec3 center = room.ExtentsClose.CenterCell;
            IntVec3 roomDestination = IntVec3.Invalid;
            int bestDistance = int.MaxValue;
            foreach (IntVec3 cell in room.Cells)
            {
                int distance = (cell - center).LengthHorizontalSquared;
                if (distance >= bestDistance || !IsValidDestination(cell, map))
                {
                    continue;
                }

                bestDistance = distance;
                roomDestination = cell;
            }

            if (roomDestination.IsValid)
            {
                bestWealth = wealth;
                destination = roomDestination;
            }
        }

        if (!destination.IsValid)
        {
            return false;
        }

        start = RandomEdgeCell(map);
        return true;
    }

    internal static IntVec3 RandomEdgeCell(Map map) =>
        CellFinder.TryFindRandomEdgeCellWith(cell => !cell.Fogged(map), map, 0f, out IntVec3 edge)
            ? edge : CellFinder.RandomEdgeCell(map);

    private static bool IsValidRoom(Room room)
    {
        return !room.Dereferenced && room.ProperRoom && !room.OutdoorsForWork;
    }

    private static bool IsValidDestination(IntVec3 cell, Map map)
    {
        if (!map.areaManager.Home[cell] || cell.Fogged(map) || !cell.Standable(map) || map.edificeGrid[cell] != null)
        {
            return false;
        }

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i].def.category == ThingCategory.Building)
            {
                return false;
            }
        }

        return true;
    }
}
