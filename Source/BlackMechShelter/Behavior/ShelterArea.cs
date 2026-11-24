using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.BlackMechShelter;

internal readonly struct ShelterArea
{
    private const float FallbackRadius = 12f;
    private const float LocalReturnSearchRadius = 12f;
    private readonly Map map;
    private readonly Area_Home home;
    private readonly IntVec3 center;

    internal ShelterArea(Map map, LordJob_BlackMechShelter job)
    {
        this.map = map;
        home = job.FixedCenter.IsValid ? null : map.areaManager.Home;
        if (home?.TrueCount == 0 && !job.FallbackCenter.IsValid)
            job.FallbackCenter = FindColonyCenter(map);
        center = job.FixedCenter.IsValid ? job.FixedCenter : job.FallbackCenter;
    }

    internal bool TryGetHomeArea(out Area_Home area)
    {
        area = home is { TrueCount: > 0 } ? home : null;
        return area != null;
    }

    internal bool Contains(IntVec3 cell) => cell.InBounds(map) && ContainsFast(cell);

    internal bool ContainsFast(IntVec3 cell) =>
        home is { TrueCount: > 0 } ? home[cell] : cell.InHorDistOf(center, FallbackRadius);

    internal IntVec3 FindReturnCell(Pawn pawn, bool onFoot = true)
    {
        TraverseParms traverse = onFoot ? default : TraverseParms.For(pawn);
        bool avoidDanger = !onFoot;
        IntVec3 pawnPos = pawn.Position;

        if (home is { TrueCount: > 0 })
        {
            // 仅当家园区大于局部圆时，先在小半径内按距离递增快速寻找首个安全可达居住格。
            int localCount = GenRadial.NumCellsInRadius(LocalReturnSearchRadius);
            if (home.TrueCount > localCount)
            {
                for (int i = 1; i < localCount; i++)
                {
                    IntVec3 cell = pawnPos + GenRadial.RadialPattern[i];
                    if (!cell.InBounds(map) || !home[cell])
                        continue;
                    if (IsSafeCellInside(pawn, cell, avoidDanger) && CanUseDestination(pawn, cell, onFoot, traverse))
                        return cell;
                }
            }

            int bestDistance = int.MaxValue;
            IntVec3 best = IntVec3.Invalid;
            foreach (IntVec3 cell in home.ActiveCells)
            {
                int distance = (pawnPos - cell).LengthHorizontalSquared;
                if (distance >= bestDistance || !IsSafeCellInside(pawn, cell, avoidDanger) ||
                    !CanUseDestination(pawn, cell, onFoot, traverse))
                    continue;
                best = cell;
                bestDistance = distance;
            }
            return best;
        }

        int fallbackCells = GenRadial.NumCellsInRadius(FallbackRadius);
        int bestFallbackDist = int.MaxValue;
        IntVec3 bestFallback = IntVec3.Invalid;
        for (int i = 0; i < fallbackCells; i++)
        {
            IntVec3 cell = center + GenRadial.RadialPattern[i];
            int distance = (pawnPos - cell).LengthHorizontalSquared;
            if (distance >= bestFallbackDist || !cell.InBounds(map) ||
                !IsSafeCellInside(pawn, cell, avoidDanger) || !CanUseDestination(pawn, cell, onFoot, traverse))
                continue;
            bestFallback = cell;
            bestFallbackDist = distance;
        }
        return bestFallback;
    }

    internal IntVec3 FindRetreatCell(Pawn pawn, Thing threat, float radius, bool onFoot)
    {
        IntVec3 pawnPos = pawn.Position;
        IntVec3 threatPos = threat.Position;
        int bestDistance = (pawnPos - threatPos).LengthHorizontalSquared;
        IntVec3 best = IntVec3.Invalid;
        TraverseParms traverse = onFoot ? default : TraverseParms.For(pawn);

        // 由外圈向内圈倒序遍历，尽快建立较大的距离下界以剪枝内圈的昂贵检查。
        int count = GenRadial.NumCellsInRadius(radius);
        for (int i = count - 1; i >= 1; i--)
        {
            IntVec3 cell = pawnPos + GenRadial.RadialPattern[i];
            int distance = (cell - threatPos).LengthHorizontalSquared;
            if (distance <= bestDistance || !Contains(cell) || !IsSafeCellInside(pawn, cell, avoidDanger: true) ||
                !CanUseDestination(pawn, cell, onFoot, traverse))
                continue;
            bestDistance = distance;
            best = cell;
        }

        return best;
    }

    internal IntVec3 FindWanderCell(Pawn pawn)
    {
        int localCells = GenRadial.NumCellsInRadius(5f);
        for (int i = 0; i < 12; i++)
        {
            IntVec3 cell = pawn.Position + GenRadial.RadialPattern[Rand.Range(1, localCells)];
            if (Contains(cell) && IsSafeCellInside(pawn, cell, avoidDanger: true) &&
                pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
                return cell;
        }

        return IntVec3.Invalid;
    }

    private bool IsSafeCellInside(Pawn pawn, IntVec3 cell, bool avoidDanger)
    {
        if (!cell.Standable(map) || cell.Fogged(map))
            return false;

        List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
            if (thing is Pawn || (avoidDanger && thing is Fire))
                return false;
        }

        return !avoidDanger || !PawnUtility.KnownDangerAt(cell, map, pawn);
    }

    // 闪现能越过障碍，但落点不能是到期后无法步行撤出的密室。
    private bool CanUseDestination(Pawn pawn, IntVec3 cell, bool onFoot, TraverseParms traverse) => onFoot
        ? pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly)
        : map.reachability.CanReachMapEdge(cell, traverse);

    private static IntVec3 FindColonyCenter(Map map)
    {
        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        if (buildings.Count == 0)
            return map.Center;

        long x = 0;
        long z = 0;
        for (int i = 0; i < buildings.Count; i++)
        {
            x += buildings[i].Position.x;
            z += buildings[i].Position.z;
        }

        IntVec3 centroid = new((int)(x / buildings.Count), 0, (int)(z / buildings.Count));
        IntVec3 center = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < buildings.Count; i++)
        {
            IntVec3 pos = buildings[i].Position;
            int distance = (pos - centroid).LengthHorizontalSquared;
            if (distance < bestDistance)
            {
                center = pos;
                bestDistance = distance;
            }
        }

        return center;
    }
}
