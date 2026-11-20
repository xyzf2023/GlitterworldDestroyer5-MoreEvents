using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.MechClusterQuests;

public sealed class GenStep_MechClusterQuest : GenStep
{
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
            foreach (Thing thing in spawned)
                if (thing.Spawned)
                    thing.Destroy(DestroyMode.QuestLogic);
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

        foreach (MechClusterQuestObjective objective in site.Clusters)
        {
            if (objective.destroyed)
                continue;
            MechClusterSketch sketch = MakeSketch(objective.points, map, needsGuard: locations.Count == 0);
            foreach (SketchThing thing in sketch.buildingsSketch.Things.ToList())
            {
                var tags = thing.def.building?.buildingTags;
                if (tags?.Contains(MechClusterGenerator.MechClusterActivatorTag) == true ||
                    tags?.Contains(MechClusterGenerator.MechClusterProblemCauserTag) == true ||
                    thing.def.GetCompProperties<CompProperties_CausesGameCondition>() != null)
                    sketch.buildingsSketch.Remove(thing);
            }
            IntVec3 device = AddBuilding(sketch, deviceDef, objective.hitPoints);
            if (needsActivator)
            {
                AddBuilding(sketch, ThingDefOf.ActivatorProximity);
                needsActivator = false;
            }
            CellRect bounds = sketch.buildingsSketch.OccupiedRect;
            if (sketch.pawns != null)
                foreach (var mech in sketch.pawns)
                    bounds = bounds.Encapsulate(mech.position);
            IntVec3 offset = ground.FindOffset(bounds, footprints);
            footprints.Add(bounds.MovedBy(offset).ExpandedBy(4));
            locations.Add((objective, device + offset, bounds.MovedBy(offset)));
            // 先组合全部蓝图，再一次性调用原版生成器。所有建筑和机体由同一防守组接管。
            merged.buildingsSketch.MergeAt(sketch.buildingsSketch, offset, wipeIfCollides: false);
            if (sketch.pawns != null)
                foreach (var mech in sketch.pawns)
                    merged.pawns.Add(new MechClusterSketch.Mech(mech.kindDef) { position = mech.position + offset });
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
        // 原版只有成功返回时才交出生成清单。异常中断时也要收回本次已经落地的守军和建筑。
        var before = new HashSet<Thing>(map.listerThings.AllThings);
        try
        {
            spawned.AddRange(MechClusterUtility.SpawnCluster(center, map, merged, dropInPods: false));
        }
        catch
        {
            spawned.AddRange(map.listerThings.AllThings.Where(t => (t is Building || t is Pawn) && !before.Contains(t)));
            throw;
        }
        var buildings = spawned.OfType<Building>().ToList();
        var devices = buildings.Where(b => b.def == deviceDef).ToList();
        var sensor = buildings.SingleOrDefault(b => b.def == ThingDefOf.ActivatorProximity);
        if (devices.Count != locations.Count || (sensor != null) != site.NeedsActivator)
            throw new InvalidOperationException("已生成的设备或启动器数量与地点蓝图不符。");
        Lord group = map.lordManager.LordOf(devices[0]);
        if (group == null)
            throw new InvalidOperationException("原版集群未建立守军。");
        foreach (var (objective, cell, bounds) in locations)
        {
            // 原版允许在邻格着地，按各自互不相交的占地区域认领设备。
            Building building = devices.Find(b => b.Position == cell) ?? devices.Find(b => bounds.ExpandedBy(2).Contains(b.Position));
            if (building == null)
                throw new InvalidOperationException($"集群目标未在预留位置 {cell} 生成。");
            devices.Remove(building);
            objective.Bind(site, building);
        }
        foreach (Building building in buildings)
            if (building.TryGetComp<CompCanBeDormant>() != null && !group.ownedBuildings.Contains(building))
                group.AddBuilding(building);
        site.RegisterDefenders(group, sensor);
        if (!site.Awake)
            GenStep_SleepingMechanoids.SendMechanoidsToSleepImmediately(group.ownedPawns.ToList());
        MapGenerator.UsedRects.AddRange(footprints.Skip(previousFootprints));
        MapGenerator.SetVar("RectOfInterest", merged.buildingsSketch.OccupiedRect.MovedBy(center));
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
        PawnKindDef guard = DefDatabase<PawnKindDef>.AllDefs.Where(MechClusterGenerator.MechKindSuitableForCluster)
            .MinBy(p => p.combatPower);
        sketch = Generate(Math.Max(1f, points - guard.combatPower));
        sketch.pawns ??= new List<MechClusterSketch.Mech>();
        CellRect rect = sketch.buildingsSketch.OccupiedRect;
        IntVec3 cell = rect.IsEmpty ? IntVec3.Zero : new IntVec3(rect.maxX + 1, 0, rect.CenterCell.z);
        while (sketch.pawns.Any(p => p.position == cell))
            cell.x++;
        sketch.pawns.Add(new MechClusterSketch.Mech(guard) { position = cell });
        return sketch;
    }

    private static IntVec3 AddBuilding(MechClusterSketch cluster, ThingDef def, int hitPoints = -1)
    {
        Sketch sketch = cluster.buildingsSketch;
        CellRect bounds = sketch.Empty ? CellRect.SingleCell(IntVec3.Zero) : sketch.OccupiedRect;
        // 极小余数也必须放下完整设备，蓝图内部拥挤时可紧贴原轮廓向外延伸。
        foreach (IntVec3 cell in bounds.ExpandedBy(Math.Max(def.size.x, def.size.z) + 1)
                     .OrderBy(c => c.DistanceToSquared(bounds.CenterCell)))
        {
            CellRect rect = GenAdj.OccupiedRect(cell, Rot4.North, def.size);
            if (sketch.Things.Any(t => t.OccupiedRect.Overlaps(rect)) ||
                cluster.pawns?.Any(p => rect.Contains(p.position)) == true)
                continue;
            if (sketch.AddThing(def, cell, Rot4.North, hitPoints: hitPoints > 0 ? hitPoints : null,
                    wipeIfCollides: false, spawnOrder: 1.5f))
                return cell;
        }
        throw new InvalidOperationException($"蓝图无法容纳 {def.defName}。");
    }
}
