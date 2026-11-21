using System.Collections.Generic;
using System.Linq;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandSiteSelection
{
    private const float InitialSearchRadius = 12f;
    private const float FlatPreferenceDistance = 3f;

    internal static bool TryFind(IEnumerable<Map> colonies, out PlanetTile siteTile)
    {
        siteTile = PlanetTile.Invalid;
        PlanetTile[] origins = colonies.Select(map => map.Tile).ToArray();
        if (origins.Length == 0)
            return false;

        PlanetTile closest = PlanetTile.Invalid;
        PlanetTile closestFlat = PlanetTile.Invalid;
        float closestDistance = float.PositiveInfinity;
        float closestFlatDistance = float.PositiveInfinity;
        float maximumRadius = origins.Max(origin => origin.Layer.ApproxDistanceInTiles(Mathf.PI));
        float searchRadius = Mathf.Min(InitialSearchRadius, maximumRadius);
        List<PlanetTile> nearbyTiles = new();

        float RequiredRadius() => Mathf.Min(maximumRadius,
            Mathf.Min(closestDistance + FlatPreferenceDistance, closestFlatDistance));

        while (true)
        {
            foreach (PlanetTile origin in origins)
            {
                PlanetLayer layer = origin.Layer;
                Vector3 originCenter = layer.GetTileCenter(origin).normalized;
                float radius = Mathf.Min(searchRadius, RequiredRadius());

                float DistanceFromOrigin(PlanetTile tile) => layer.ApproxDistanceInTiles(
                    Mathf.Acos(Mathf.Clamp(Vector3.Dot(originCenter, layer.GetTileCenter(tile).normalized), -1f, 1f)));

                // 沿地块邻接关系枚举直线半径内的区域，枚举时允许跨过水域和山脉。
                nearbyTiles.Clear();
                layer.Filler.FloodFill(origin, tile => tile == origin || DistanceFromOrigin(tile) <= radius, nearbyTiles.Add);

                // 可达性查询也可能使用原版的地块遍历器，因此在枚举完成后检查。
                foreach (PlanetTile tile in nearbyTiles)
                {
                    if (tile == origin)
                        continue;

                    float distance = DistanceFromOrigin(tile);
                    if (distance > closestDistance + FlatPreferenceDistance || distance >= closestFlatDistance)
                        continue;

                    Tile terrain = tile.Tile;
                    bool flat = terrain.hilliness == Hilliness.Flat;
                    if ((!flat && distance >= closestDistance) || terrain.WaterCovered || Find.World.Impassable(tile) ||
                        Find.WorldObjects.AnyWorldObjectAt(tile) || !TileFinder.IsValidTileForNewSettlement(tile) ||
                        !Find.WorldReachability.CanReach(origin, tile))
                        continue;

                    if (distance < closestDistance)
                    {
                        closest = tile;
                        closestDistance = distance;
                    }
                    if (flat)
                    {
                        closestFlat = tile;
                        closestFlatDistance = distance;
                    }
                }
            }

            // 首轮优先搜索近处。候选不足时扩圈，直到涵盖可能改进结果的地块。
            float requiredRadius = RequiredRadius();
            if (searchRadius >= requiredRadius)
                break;
            searchRadius = Mathf.Min(searchRadius * 2f, requiredRadius);
        }

        // 只在最短直线距离附近优先选平地，其余时候选最近的可达地块。
        siteTile = closestFlat.Valid && closestFlatDistance <= closestDistance + FlatPreferenceDistance
            ? closestFlat : closest;
        return siteTile.Valid;
    }
}
