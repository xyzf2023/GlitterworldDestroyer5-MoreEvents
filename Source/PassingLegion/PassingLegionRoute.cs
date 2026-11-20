using System.Linq;
using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.PassingLegion;

internal static class PassingLegionRoute
{
    internal static bool HasRoute(Map map) =>
        PassingGroupRoute.Find(map, cell => CanFitEscorts(map, cell), firstOnly: true, out _, out _);

    internal static bool TryFind(Map map, out IntVec3 entry, out IntVec3 exit, out IntVec3[] escortCells)
    {
        escortCells = null;
        if (!PassingGroupRoute.Find(map, cell => CanFitEscorts(map, cell), firstOnly: false, out entry, out exit))
            return false;

        escortCells = new IntVec3[PassingLegionFormation.EscortCount];
        PassingLegionFormation.FindSpawnSlots(map, entry, escortCells);
        return true;
    }

    private static bool CanFitEscorts(Map map, IntVec3 cell) =>
        PassingGroupFormation.SpawnSlots(map, cell, PassingLegionFormation.FallbackRadius)
            .Take(PassingLegionFormation.EscortCount).Count() == PassingLegionFormation.EscortCount;
}
