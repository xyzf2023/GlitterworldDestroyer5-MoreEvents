using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.MechClusterQuests;

public sealed class GenStep_MechClusterQuest : GenStep
{
    private static PawnKindDef cheapestClusterGuard;

    public override int SeedPart => 193720451;

    public override void Generate(Map map, GenStepParams parms)
    {
        var site = (MechClusterQuestSite)map.Parent;
        if (site.EffectSource == null)
            return;
        var spawned = new List<Thing>();
        try
        {
            Generate(map, site, spawned);
        }
        catch (Exception ex)
        {
            // 地形或第三方蓝图异常时撤销本次布置；下次进入地点仍可生成，目标进度保持不变。
            Log.Error($"[GD5ME] 无法在 {site.Tile} 布置任务集群：{ex}");
            site.ForgetGeneratedGroup();
            for (int i = 0; i < spawned.Count; i++)
            {
                if (spawned[i].Spawned)
                    spawned[i].Destroy(DestroyMode.QuestLogic);
            }
        }
    }

    private static void Generate(Map map, MechClusterQuestSite site, List<Thing> spawned)
    {
        var merged = new MechClusterSketch(new Sketch(), new List<MechClusterSketch.Mech>(), !site.Awake);
        var locations = new List<(MechClusterQuestObjective objective, IntVec3 cell, CellRect bounds)>();
        var footprints = new List<CellRect>(MapGenerator.UsedRects);
        int previousFootprints = footprints.Count;
        bool needsActivator = site.NeedsActivator;
        ThingDef deviceDef = site.EffectSource.def;
        var ground = new MechClusterQuestGround(map);

        IReadOnlyList<MechClusterQuestObjective> clusters = site.Clusters;
        for (int c = 0; c < clusters.Count; c++)
        {
            MechClusterQuestObjective objective = clusters[c];
            if (objective.destroyed)
                continue;

            MechClusterSketch sketch = MakeSketch(objective.points, map, needsGuard: locations.Count == 0);
            List<SketchThing> sketchThings = sketch.buildingsSketch.Things;
            for (int i = sketchThings.Count - 1; i >= 0; i--)
            {
                SketchThing thing = sketchThings[i];
                List<string> tags = thing.def.building?.buildingTags;
                if (tags?.Contains(MechClusterGenerator.MechClusterActivatorTag) == true
                    || tags?.Contains(MechClusterGenerator.MechClusterProblemCauserTag) == true
                    || thing.def.GetCompProperties<CompProperties_CausesGameCondition>() != null)
                {
                    sketch.buildingsSketch.Remove(thing);
                }
            }

            IntVec3 device = AddBuilding(sketch, deviceDef, objective.hitPoints);
            if (needsActivator)
            {
                AddBuilding(sketch, ThingDefOf.ActivatorProximity);
                needsActivator = false;
            }
            CellRect bounds = sketch.buildingsSketch.OccupiedRect;
            if (sketch.pawns != null)
            {
                for (int i = 0; i < sketch.pawns.Count; i++)
                    bounds = bounds.Encapsulate(sketch.pawns[i].position);
            }
            IntVec3 offset = ground.FindOffset(bounds, footprints);
            footprints.Add(bounds.MovedBy(offset).ExpandedBy(4));
            locations.Add((objective, device + offset, bounds.MovedBy(offset)));
            // 先组合全部蓝图，再一次性调用原版生成器。所有建筑和机体由同一防守组接管。
            merged.buildingsSketch.MergeAt(sketch.buildingsSketch, offset, wipeIfCollides: false);
            if (sketch.pawns != null)
            {
                for (int i = 0; i < sketch.pawns.Count; i++)
                {
                    MechClusterSketch.Mech mech = sketch.pawns[i];
                    merged.pawns.Add(new MechClusterSketch.Mech(mech.kindDef) { position = mech.position + offset });
                }
            }
        }

        ground.Prepare(merged);
        IntVec3 center = merged.buildingsSketch.OccupiedCenter;
        merged.buildingsSketch.MoveBy(-center);
        for (int i = 0; i < merged.pawns.Count; i++)
        {
            var mech = merged.pawns[i];
            mech.position -= center;
            merged.pawns[i] = mech;
        }

        // 原版只有成功返回时才交出生成清单。异常中断时只需收回本次新落地的建筑与单位，快照仅记录建筑和 Pawn。
        var before = new HashSet<Thing>();
        List<Thing> existingThings = map.listerThings.AllThings;
        for (int i = 0; i < existingThings.Count; i++)
        {
            Thing thing = existingThings[i];
            if (thing is Building or Pawn)
                before.Add(thing);
        }

        try
        {
            spawned.AddRange(MechClusterUtility.SpawnCluster(center, map, merged, dropInPods: false));
        }
        catch
        {
            List<Thing> currentThings = map.listerThings.AllThings;
            for (int i = 0; i < currentThings.Count; i++)
            {
                Thing thing = currentThings[i];
                if (thing is Building or Pawn && !before.Contains(thing))
                    spawned.Add(thing);
            }
            throw;
        }

        var buildings = new List<Building>(spawned.Count);
        var devices = new List<Building>(locations.Count);
        Building sensor = null;
        int sensorCount = 0;
        for (int i = 0; i < spawned.Count; i++)
        {
            if (spawned[i] is not Building building)
                continue;
            buildings.Add(building);
            if (building.def == deviceDef)
                devices.Add(building);
            if (building.def == ThingDefOf.ActivatorProximity)
            {
                sensor = building;
                sensorCount++;
            }
        }

        if (devices.Count != locations.Count || sensorCount > 1 || (sensor != null) != site.NeedsActivator)
            throw new InvalidOperationException("已生成的设备或启动器数量与地点蓝图不符。");

        Lord group = map.lordManager.LordOf(devices[0]);
        if (group == null)
            throw new InvalidOperationException("原版集群未建立守军。");

        for (int i = 0; i < locations.Count; i++)
        {
            var (objective, cell, bounds) = locations[i];
            // 原版允许在邻格着地，按各自互不相交的占地区域认领设备。
            Building building = null;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j].Position == cell)
                {
                    building = devices[j];
                    devices.RemoveAt(j);
                    break;
                }
            }
            if (building == null)
            {
                CellRect expanded = bounds.ExpandedBy(2);
                for (int j = 0; j < devices.Count; j++)
                {
                    if (expanded.Contains(devices[j].Position))
                    {
                        building = devices[j];
                        devices.RemoveAt(j);
                        break;
                    }
                }
            }
            if (building == null)
                throw new InvalidOperationException($"集群目标未在预留位置 {cell} 生成。");
            objective.Bind(site, building);
        }

        var ownedBuildings = new HashSet<Building>(group.ownedBuildings);
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = buildings[i];
            if (building.TryGetComp<CompCanBeDormant>() != null && ownedBuildings.Add(building))
                group.AddBuilding(building);
        }

        site.RegisterDefenders(group, sensor);
        if (!site.Awake)
            GenStep_SleepingMechanoids.SendMechanoidsToSleepImmediately(group.ownedPawns);

        for (int i = previousFootprints; i < footprints.Count; i++)
            MapGenerator.UsedRects.Add(footprints[i]);
        MapGenerator.SetVar("RectOfInterest", merged.buildingsSketch.OccupiedRect.MovedBy(center));
    }

    private static PawnKindDef GetCheapestClusterGuard()
    {
        if (cheapestClusterGuard != null)
            return cheapestClusterGuard;

        List<PawnKindDef> allKinds = DefDatabase<PawnKindDef>.AllDefsListForReading;
        PawnKindDef best = null;
        float bestPower = float.MaxValue;
        for (int i = 0; i < allKinds.Count; i++)
        {
            PawnKindDef kind = allKinds[i];
            if (MechClusterGenerator.MechKindSuitableForCluster(kind) && kind.combatPower < bestPower)
            {
                best = kind;
                bestPower = kind.combatPower;
            }
        }
        cheapestClusterGuard = best;
        return best;
    }

    private static MechClusterSketch MakeSketch(int points, Map map, bool needsGuard)
    {
        // 本体前缀按当前倍率乘回已结算的点数，即使玩家途中改了设置也不会二次缩放。
        MechClusterSketch Generate(float budget) => MechClusterGenerator.GenerateClusterSketch(
            budget / ClusterAftermathUtility.ClusterRate, map, startDormant: true, forceNoConditionCauser: true);
        MechClusterSketch sketch = Generate(points);
        if (!needsGuard || !sketch.pawns.NullOrEmpty())
            return sketch;

        // 首座集群抽到纯建筑蓝图时，先从其预算拨出一名原版集群守军的费用。
        PawnKindDef guard = GetCheapestClusterGuard();
        sketch = Generate(Math.Max(1f, points - guard.combatPower));
        sketch.pawns ??= new List<MechClusterSketch.Mech>();
        CellRect rect = sketch.buildingsSketch.OccupiedRect;
        IntVec3 cell = rect.IsEmpty ? IntVec3.Zero : new IntVec3(rect.maxX + 1, 0, rect.CenterCell.z);
        while (ContainsPawnAt(sketch.pawns, cell))
            cell.x++;
        sketch.pawns.Add(new MechClusterSketch.Mech(guard) { position = cell });
        return sketch;
    }

    private static bool ContainsPawnAt(List<MechClusterSketch.Mech> pawns, IntVec3 cell)
    {
        for (int i = 0; i < pawns.Count; i++)
        {
            if (pawns[i].position == cell)
                return true;
        }
        return false;
    }

    private static IntVec3 AddBuilding(MechClusterSketch cluster, ThingDef def, int hitPoints = -1)
    {
        Sketch sketch = cluster.buildingsSketch;
        CellRect bounds = sketch.Empty ? CellRect.SingleCell(IntVec3.Zero) : sketch.OccupiedRect;
        int expand = Math.Max(def.size.x, def.size.z) + 1;
        CellRect searchRect = bounds.ExpandedBy(expand);
        IntVec3 center = bounds.CenterCell;

        // 构建局部 2D 占位图，用 O(sizeX * sizeZ) 网格查重取代每格遍历所有建筑和单位。
        CellRect gridRect = searchRect.ExpandedBy(expand);
        int width = gridRect.Width;
        int height = gridRect.Height;
        int baseX = gridRect.minX;
        int baseZ = gridRect.minZ;
        bool[] occupied = new bool[width * height];

        List<SketchThing> things = sketch.Things;
        for (int i = 0; i < things.Count; i++)
        {
            CellRect rect = things[i].OccupiedRect;
            for (int x = rect.minX; x <= rect.maxX; x++)
            {
                int gx = x - baseX;
                if ((uint)gx >= (uint)width) continue;
                for (int z = rect.minZ; z <= rect.maxZ; z++)
                {
                    int gz = z - baseZ;
                    if ((uint)gz < (uint)height)
                        occupied[gz * width + gx] = true;
                }
            }
        }
        if (cluster.pawns != null)
        {
            for (int i = 0; i < cluster.pawns.Count; i++)
            {
                IntVec3 pos = cluster.pawns[i].position;
                int gx = pos.x - baseX;
                int gz = pos.z - baseZ;
                if ((uint)gx < (uint)width && (uint)gz < (uint)height)
                    occupied[gz * width + gx] = true;
            }
        }

        // 在搜索范围内找距离中心最近的无重叠位置，避免全量排序与闭包分配。
        IntVec3 bestCell = IntVec3.Invalid;
        int bestDistSq = int.MaxValue;
        for (int x = searchRect.minX; x <= searchRect.maxX; x++)
        {
            int dx = x - center.x;
            int dxSq = dx * dx;
            for (int z = searchRect.minZ; z <= searchRect.maxZ; z++)
            {
                int dz = z - center.z;
                int distSq = dxSq + dz * dz;
                if (distSq >= bestDistSq)
                    continue;

                IntVec3 cell = new(x, 0, z);
                CellRect rect = GenAdj.OccupiedRect(cell, Rot4.North, def.size);
                bool blocked = false;
                for (int rx = rect.minX; rx <= rect.maxX && !blocked; rx++)
                {
                    int gx = rx - baseX;
                    for (int rz = rect.minZ; rz <= rect.maxZ; rz++)
                    {
                        int gz = rz - baseZ;
                        if (occupied[gz * width + gx])
                        {
                            blocked = true;
                            break;
                        }
                    }
                }
                if (blocked)
                    continue;

                bestDistSq = distSq;
                bestCell = cell;
            }
        }

        if (bestCell.IsValid && sketch.AddThing(def, bestCell, Rot4.North,
            hitPoints: hitPoints > 0 ? hitPoints : null, wipeIfCollides: false, spawnOrder: 1.5f))
        {
            return bestCell;
        }
        throw new InvalidOperationException($"蓝图无法容纳 {def.defName}。");
    }
}
