using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

public sealed class IncidentWorker_CrashedMechCluster : IncidentWorker_MechCluster
{
    private sealed class DebugIncidentParms : IncidentParms { }

    internal bool TryExecuteDebug(Map map)
    {
        if (!Prefs.DevMode || map == null || !map.Tile.Valid)
            return false;

        // 直接进入与正常事件相同的投放流程，空测试地图也不受叙事者的殖民者人数门槛限制。
        return TryExecuteWorker(new DebugIncidentParms
        {
            target = map,
            points = Math.Max(2500f, StorytellerUtility.DefaultThreatPointsNow(map)),
            forced = true
        });
    }

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return base.CanFireNowSub(parms) && CanStartLanding(parms);
    }

    private bool CanStartLanding(IncidentParms parms)
    {
        return ModsConfig.RoyaltyActive && Faction.OfMechanoids != null
            && parms.target is Map map && map.Tile.Valid
            && (def.TargetAllowed(map) || (Prefs.DevMode && parms is DebugIncidentParms))
            && CrashedClusterDefOf.GD5ME_CrashedClusterPod != null
            && map.listerThings.ThingsOfDef(CrashedClusterDefOf.GD5ME_CrashedClusterPod).Count == 0;
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (!CanStartLanding(parms) || !float.IsFinite(parms.points) || parms.points <= 0f)
            return false;

        Map map = (Map)parms.target;
        // 闪毁本体在这个原版入口调整点数，避免再次乘以威胁倍率。
        MechClusterSketch sketch = MechClusterGenerator.GenerateClusterSketch(parms.points, map);
        CrashedClusterLayout layout = CrashedClusterLayout.TryCreate(sketch, map);
        if (layout == null)
            return false;

        CellRect clusterBounds = sketch.buildingsSketch.OccupiedRect.MovedBy(layout.Center);
        List<CrashedClusterPod> pods = new(layout.Entries.Count);
        bool deployed = false;
        try
        {
            // 先备齐所有舱和尸体；任一机型缺少可用尸体时，不向地图投放残缺的一批。
            foreach (CrashedClusterLayout.Entry entry in layout.Entries)
            {
                CrashedClusterPod pod = MakePod(entry, map, clusterBounds);
                if (pod == null)
                    return false;
                pods.Add(pod);
            }

            for (int i = 0; i < pods.Count; i++)
            {
                if (GenSpawn.Spawn(pods[i], layout.Entries[i].Cell, map) != pods[i] || !pods[i].Spawned)
                    return false;
            }
            deployed = true;
        }
        finally
        {
            if (!deployed)
            {
                foreach (CrashedClusterPod pod in pods)
                {
                    if (!pod.Destroyed)
                        pod.Destroy();
                }
            }
        }

        // 信件定位地图坐标，空投舱销毁后仍可回到现场。
        SendStandardLetter(parms, new LookTargets(layout.Center, map));
        return true;
    }

    private static CrashedClusterPod MakePod(CrashedClusterLayout.Entry entry, Map map, CellRect clusterBounds)
    {
        Thing cargo = entry.Kind != null
            ? CrashedClusterCorpses.Generate(entry.Kind, map)
            : ThingMaker.MakeThing(entry.Def, entry.Stuff);
        if (cargo == null)
            return null;

        try
        {
            if (cargo is Building building)
                CrashedClusterBuildings.Prepare(building);
            return CrashedClusterPod.Make(CrashedClusterDefOf.GD5ME_CrashedClusterPod, cargo, entry.Rotation,
                clusterBounds);
        }
        finally
        {
            if (cargo.holdingOwner == null && !cargo.Destroyed)
                cargo.Destroy();
        }
    }
}
