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

        int originCount = origins.Length;
        Vector3[] originCenters = new Vector3[originCount];
        float[] tilesPerRadians = new float[originCount];
        HashSet<PlanetTile>[] checkedByOrigin = new HashSet<PlanetTile>[originCount];
        float maximumRadius = 0f;
        for (int i = 0; i < originCount; i++)
        {
            PlanetLayer layer = origins[i].Layer;
            originCenters[i] = layer.GetTileCenter(origins[i]).normalized;
            float halfCircumference = layer.ApproxDistanceInTiles(Mathf.PI);
            if (halfCircumference > maximumRadius)
                maximumRadius = halfCircumference;
            tilesPerRadians[i] = halfCircumference / Mathf.PI;
            checkedByOrigin[i] = new HashSet<PlanetTile>();
        }

        PlanetTile closest = PlanetTile.Invalid;
        PlanetTile closestFlat = PlanetTile.Invalid;
        float closestDistance = float.PositiveInfinity;
        float closestFlatDistance = float.PositiveInfinity;
        float searchRadius = Mathf.Min(InitialSearchRadius, maximumRadius);
        List<PlanetTile> nearbyTiles = new();

        float RequiredRadius() => Mathf.Min(maximumRadius,
            Mathf.Min(closestDistance + FlatPreferenceDistance, closestFlatDistance));

        while (true)
        {
            for (int o = 0; o < originCount; o++)
            {
                PlanetTile origin = origins[o];
                PlanetLayer layer = origin.Layer;
                Vector3 originCenter = originCenters[o];
                float tilesPerRad = tilesPerRadians[o];
                HashSet<PlanetTile> visited = checkedByOrigin[o];
                float radius = Mathf.Min(searchRadius, RequiredRadius());
                float maxAngle = Mathf.Min(Mathf.PI, radius / tilesPerRad);
                // 利用球面点积的单调性做快速 FloodFill 剪枝，留出微小余量避免浮点漏格。
                float minDot = Mathf.Cos(maxAngle) - 1e-4f;

                nearbyTiles.Clear();
                layer.Filler.FloodFill(origin,
                    tile => tile == origin || Vector3.Dot(originCenter, layer.GetTileCenter(tile).normalized) >= minDot,
                    nearbyTiles.Add);

                // 可达性查询也可能使用原版的地块遍历器，因此在枚举完成后检查；跳过上一轮已检查的内圈地块。
                for (int i = 0; i < nearbyTiles.Count; i++)
                {
                    PlanetTile tile = nearbyTiles[i];
                    if (tile == origin || !visited.Add(tile))
                        continue;

                    float dot = Mathf.Clamp(Vector3.Dot(originCenter, layer.GetTileCenter(tile).normalized), -1f, 1f);
                    float distance = Mathf.Acos(dot) * tilesPerRad;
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
