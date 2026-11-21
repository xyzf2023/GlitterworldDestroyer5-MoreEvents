using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.BlackMechShelter;

internal readonly struct ShelterArea
{
    private const float FallbackRadius = 12f;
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

    internal bool Contains(IntVec3 cell) => cell.InBounds(map) &&
        (home is { TrueCount: > 0 } ? home[cell] : cell.InHorDistOf(center, FallbackRadius));

    internal IntVec3 FindReturnCell(Pawn pawn, bool onFoot = true)
    {
        IEnumerable<IntVec3> candidates = home is { TrueCount: > 0 }
            ? home.ActiveCells
            : GenRadial.RadialCellsAround(center, FallbackRadius, useCenter: true);
        int bestDistance = int.MaxValue;
        IntVec3 best = IntVec3.Invalid;
        foreach (IntVec3 cell in candidates)
        {
            int distance = (pawn.Position - cell).LengthHorizontalSquared;
            if (distance >= bestDistance || !IsSafeCell(pawn, cell, avoidDanger: !onFoot) ||
                !CanUseDestination(pawn, cell, onFoot))
                continue;
            best = cell;
            bestDistance = distance;
        }

        return best;
    }

    internal IntVec3 FindRetreatCell(Pawn pawn, Thing threat, float radius, bool onFoot)
    {
        int bestDistance = (pawn.Position - threat.Position).LengthHorizontalSquared;
        IntVec3 best = IntVec3.Invalid;
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, radius, useCenter: false))
        {
            int distance = (cell - threat.Position).LengthHorizontalSquared;
            if (distance <= bestDistance || !IsSafeCell(pawn, cell, avoidDanger: true) ||
                !CanUseDestination(pawn, cell, onFoot))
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
            if (IsSafeCell(pawn, cell, avoidDanger: true) && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
                return cell;
        }

        return IntVec3.Invalid;
    }

    private bool IsSafeCell(Pawn pawn, IntVec3 cell, bool avoidDanger = false) => Contains(cell) &&
        cell.Standable(map) && !cell.Fogged(map) && cell.GetFirstPawn(map) == null &&
        (!avoidDanger || (cell.GetFirstThing<Fire>(map) == null && !PawnUtility.KnownDangerAt(cell, map, pawn)));

    // 闪现能越过障碍，但落点不能是到期后无法步行撤出的密室。
    private bool CanUseDestination(Pawn pawn, IntVec3 cell, bool onFoot) => onFoot
        ? pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly)
        : map.reachability.CanReachMapEdge(cell, TraverseParms.For(pawn));

    private static IntVec3 FindColonyCenter(Map map)
    {
        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        if (buildings.Count == 0)
            return map.Center;

        long x = 0;
        long z = 0;
        foreach (Building building in buildings)
        {
            x += building.Position.x;
            z += building.Position.z;
        }

        IntVec3 centroid = new((int)(x / buildings.Count), 0, (int)(z / buildings.Count));
        IntVec3 center = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        foreach (Building building in buildings)
        {
            int distance = (building.Position - centroid).LengthHorizontalSquared;
            if (distance < bestDistance)
            {
                center = building.Position;
                bestDistance = distance;
            }
        }

        return center;
    }
}
