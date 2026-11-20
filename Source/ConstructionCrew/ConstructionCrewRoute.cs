using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.ConstructionCrew;

internal static class ConstructionCrewRoute
{
    private const int MaxSpawnRadius = 24;
    internal static int MaxSpawnCells => GenRadial.NumCellsInRadius(MaxSpawnRadius);

    internal static bool HasRoute(Map map, int followerCount) =>
        PassingGroupRoute.Find(map, cell => CanFitFollowers(map, cell, followerCount), firstOnly: true, out _, out _);

    internal static bool TryFind(Map map, int followerCount, out IntVec3 entry, out IntVec3 exit,
        out IntVec3[] followerCells)
    {
        followerCells = null;
        if (!PassingGroupRoute.Find(map, cell => CanFitFollowers(map, cell, followerCount), firstOnly: false,
                out entry, out exit))
            return false;

        followerCells = SpawnSlots(map, entry, followerCount).ToArray();
        return followerCells.Length == followerCount;
    }

    private static bool CanFitFollowers(Map map, IntVec3 cell, int followerCount) =>
        SpawnSlots(map, cell, followerCount).Count() == followerCount;

    private static IEnumerable<IntVec3> SpawnSlots(Map map, IntVec3 cell, int followerCount)
    {
        // 随队人数增加时，沿入口附近的连通空地扩展出生范围。
        int radius = Math.Clamp(followerCount, 7, MaxSpawnRadius);
        return PassingGroupFormation.SpawnSlots(map, cell, radius).Take(followerCount);
    }
}
