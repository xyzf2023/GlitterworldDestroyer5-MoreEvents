using System.Collections.Generic;
using GD3;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechPit;

public sealed class IncidentWorker_MechPitRaid : IncidentWorker
{
    private const float MinimumWealth = 1000000f;
    private const float PointsFactor = 0.8f;

    private static readonly LargeBuildingSpawnParms SpawnParms = new()
    {
        // 与原版巨坑一致：先忽略地形承载能力，成形时由原版生成器处理地面。
        ignoreTerrainAffordance = true
    };

    // 专用参数只用于同步开发测试，使普通强制事件继续执行原有检查。
    private sealed class DebugIncidentParms : IncidentParms
    {
    }

    internal bool TryExecuteDebug(Map map)
    {
        if (!Prefs.DevMode || map == null
            || (def.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
        {
            return false;
        }

        return TryExecute(new DebugIncidentParms
        {
            target = map,
            points = 10000f,
            forced = true
        });
    }

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return base.CanFireNowSub(parms) && TryGetContext(parms, debug: false, out _, out _);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        bool debug = Prefs.DevMode && parms is DebugIncidentParms;
        // 原版事件可触发性与大型建筑候选都有同刻缓存，执行时复核地图并刷新选址。
        if (!TryGetContext(parms, debug, out Map map, out Faction faction))
        {
            return false;
        }

        float inputPoints = parms.points < 0f ? StorytellerUtility.DefaultThreatPointsNow(map) : parms.points;
        if (!float.IsFinite(inputPoints) || (!debug && inputPoints < def.minThreatPoints)
            || !LargeBuildingCellFinder.TryFindCell(out IntVec3 cell, map,
                SpawnParms.ForThing(MechPitDefOf.GD5ME_MechTunnel), forceRecalculate: true))
        {
            return false;
        }

        IncidentParms raidParms = parms.ShallowCopy();
        raidParms.faction = faction;
        raidParms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        // 步行到达仅用来计算与现有地下袭击一致的点数，实际到达由巨坑处理。
        raidParms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        raidParms.points = IncidentWorker_Raid.AdjustedRaidPoints(inputPoints,
            raidParms.raidArrivalMode, raidParms.raidStrategy, faction, PawnGroupKindDefOf.Combat,
            map, raidParms.raidAgeRestriction) * PointsFactor;
        if (!float.IsFinite(raidParms.points) || raidParms.points <= 0f)
        {
            return false;
        }

        PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(
            PawnGroupKindDefOf.Combat, raidParms);
        groupParms.forceOneDowned = false;
        if (faction.def.pawnGroupMakers.NullOrEmpty()
            || !PawnGroupMakerUtility.TryGetRandomPawnGroupMaker(groupParms, out PawnGroupMaker group))
        {
            return false;
        }

        List<Pawn> followers = new();
        Pawn leader = null;
        MechPitGroundSpawner spawner = null;
        bool committed = false;
        try
        {
            // 预警前完成编队，确保地图上开始塌陷前已准备好完整的一波。
            followers.AddRange(group.GeneratePawns(groupParms, errorOnZeroResults: false));
            if (followers.Count == 0)
            {
                return false;
            }

            leader = PawnGenerator.GeneratePawn(MechPitDefOf.Mech_tyrant, faction);
            AddReinforce_Patch.Postfix(raidParms, followers);

            spawner = (MechPitGroundSpawner)ThingMaker.MakeThing(MechPitDefOf.GD5ME_MechTunnelSpawner);
            if (!((Building_MechPit)spawner.ThingToSpawn).PrepareRaid(faction, leader, followers))
            {
                return false;
            }

            GenSpawn.Spawn(spawner, cell, map);
            committed = true;
            SendStandardLetter(parms, spawner);
            return true;
        }
        finally
        {
            if (!committed)
            {
                DiscardPreparation(spawner, leader, followers);
            }
        }
    }

    private static bool TryGetContext(IncidentParms parms, bool debug, out Map map, out Faction faction)
    {
        map = parms.target as Map;
        faction = Faction.OfMechanoids;
        return map != null && (debug || (map.IsPlayerHome && map.wealthWatcher.WealthTotal >= MinimumWealth))
            && faction != null && faction.HostileTo(Faction.OfPlayer)
            && MechPitDefOf.Mech_tyrant != null && MechPitDefOf.GD5ME_MechTunnelAssault != null
            && MechPitDefOf.GD5ME_MechTunnel != null && MechPitDefOf.GD5ME_MechTunnelSpawner != null
            && MechPitDefOf.GD5ME_MechTunnelFlyer != null
            && map.listerThings.ThingsOfDef(MechPitDefOf.GD5ME_MechTunnel).Count == 0
            && map.listerThings.ThingsOfDef(MechPitDefOf.GD5ME_MechTunnelSpawner).Count == 0;
    }

    private static void DiscardPreparation(MechPitGroundSpawner spawner, Pawn leader, List<Pawn> followers)
    {
        foreach (Pawn pawn in followers)
        {
            if (!pawn.Destroyed)
            {
                pawn.Destroy();
            }
        }

        if (leader is { Destroyed: false })
        {
            leader.Destroy();
        }

        if (spawner is not { Destroyed: false })
        {
            return;
        }

        bool previousAllowDestroy = Thing.allowDestroyNonDestroyable;
        try
        {
            Thing.allowDestroyNonDestroyable = true;
            spawner.Destroy();
        }
        finally
        {
            Thing.allowDestroyNonDestroyable = previousAllowDestroy;
        }
    }
}
