using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

public sealed class IncidentWorker_MechBurrowRaid : IncidentWorker
{
    private const float MinimumWealth = 300000f;
    private const float PointsFactor = 0.8f;
    private const int MinimumBurrows = 2;
    private const int MaximumBurrows = 10;

    // 仅用于同步执行的开发测试，不进入事件队列或存档，也不影响普通强制事件。
    private sealed class DebugIncidentParms : IncidentParms
    {
    }

    internal bool TryExecuteDebug(Map map)
    {
        if (!Prefs.DevMode || map == null
            || (def.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
            return false;

        return TryExecute(new DebugIncidentParms
        {
            target = map,
            points = 10000f,
            forced = true
        });
    }

    private static readonly LargeBuildingSpawnParms SpawnParms = new()
    {
        maxDistanceToColonyBuilding = -1f,
        minDistToEdge = 10,
        attemptNotUnderBuildings = true,
        canSpawnOnImpassable = false,
        attemptSpawnLocationType = SpawnLocationType.Outdoors
    };

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return base.CanFireNowSub(parms) && TryGetContext(parms, out _, out _, out _);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (!TryGetContext(parms, out Map map, out Faction faction, out PawnKindDef tunneler))
            return false;

        IncidentParms raidParms = parms.ShallowCopy();
        raidParms.faction = faction;
        raidParms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        // 步行到达只作为无额外倍率的点数基准，不调用其实际到达逻辑。
        raidParms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        float inputPoints = parms.points >= 0f ? parms.points : StorytellerUtility.DefaultThreatPointsNow(map);
        raidParms.points = IncidentWorker_Raid.AdjustedRaidPoints(inputPoints,
            raidParms.raidArrivalMode, raidParms.raidStrategy, faction,
            PawnGroupKindDefOf.Combat, map, raidParms.raidAgeRestriction) * PointsFactor;
        if (!float.IsFinite(raidParms.points))
            return false;
        raidParms.points = Math.Max(0f, raidParms.points);

        // 先截断到十洞再转为整数，保底洞不消耗预算，免费掘进机也不参与取整。
        int fullBurrows = (int)Math.Min(MaximumBurrows,
            Math.Floor(raidParms.points / MechBurrowPawnGroups.PointsPerBurrow));
        int desiredBurrows = Math.Max(MinimumBurrows, fullBurrows);
        List<IntVec3> cells = FindBurrowCells(map, desiredBurrows);
        if (cells.Count < MinimumBurrows)
            return false;
        fullBurrows = Math.Min(fullBurrows, cells.Count);

        PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(
            PawnGroupKindDefOf.Combat, raidParms);
        groupParms.points = MechBurrowPawnGroups.PointsPerBurrow;
        // 不重复使用事件种子，使各洞独立抽取原版编成。
        groupParms.seed = null;
        groupParms.forceOneDowned = false;
        List<PawnGroupMaker> groups = MechBurrowPawnGroups.GetEligibleGroups(groupParms);
        if (fullBurrows > 0 && groups.Count == 0)
            return false;

        List<Pawn> allPawns = new();
        List<MechBurrowGroundSpawner> spawners = new();
        bool committed = false;
        try
        {
            for (int i = 0; i < cells.Count; i++)
            {
                List<Pawn> followers = new();
                if (i < fullBurrows && !MechBurrowPawnGroups.TryGenerate(groupParms, groups, out followers))
                    return false;
                allPawns.AddRange(followers);
                followers.Shuffle();

                Pawn leader = PawnGenerator.GeneratePawn(tunneler, faction);
                allPawns.Add(leader);
                followers.Insert(0, leader);

                MechBurrowGroundSpawner spawner =
                    (MechBurrowGroundSpawner)ThingMaker.MakeThing(MechBurrowDefOf.GD5ME_MechBurrowSpawner);
                spawners.Add(spawner);
                ((Building_MechBurrow)spawner.ThingToSpawn).emergingMechanoids = followers;
            }

            // 按整场预算只调用一次闪毁后处理，不按洞重复附加，也不手动绕过其条件。
            AddReinforce_Patch.Postfix(raidParms, allPawns);
            for (int i = 0; i < spawners.Count; i++)
                GenSpawn.Spawn(spawners[i], cells[i], map);
            committed = true;

            List<Thing> letterTargets = new(spawners);
            SendStandardLetter(def.letterLabel, def.letterTextPlural ?? def.letterText,
                def.letterDef, raidParms, letterTargets);
            return true;
        }
        finally
        {
            if (!committed)
                DiscardPreparation(spawners, allPawns);
        }
    }

    private static bool TryGetContext(IncidentParms parms, out Map map,
        out Faction faction, out PawnKindDef tunneler)
    {
        map = parms.target as Map;
        faction = Faction.OfMechanoids;
        tunneler = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Tunneler");
        return map != null && map.IsPlayerHome
            && ((Prefs.DevMode && parms is DebugIncidentParms)
                || map.wealthWatcher.WealthTotal >= MinimumWealth)
            && faction != null && faction.HostileTo(Faction.OfPlayer) && tunneler != null
            && MechBurrowDefOf.GD5ME_MechBurrow != null
            && MechBurrowDefOf.GD5ME_MechBurrowSpawner != null;
    }

    private static List<IntVec3> FindBurrowCells(Map map, int count)
    {
        List<IntVec3> cells = new();
        List<CellRect> usedRects = new();
        LargeBuildingSpawnParms spawnParms = SpawnParms.ForThing(MechBurrowDefOf.GD5ME_MechBurrow);
        for (int i = 0; i < count; i++)
        {
            // 原版缓存只按游戏时刻区分，首次强制更新，避免同刻其他地图或定义的候选污染。
            if (!LargeBuildingCellFinder.TryFindCell(out IntVec3 cell, map, spawnParms,
                usedRects, forceRecalculate: i == 0))
                break;
            cells.Add(cell);
            usedRects.Add(GenAdj.OccupiedRect(cell, Rot4.North, spawnParms.Size));
        }
        return cells;
    }

    private static void DiscardPreparation(List<MechBurrowGroundSpawner> spawners, List<Pawn> pawns)
    {
        // 准备失败时尚未经过破土倒计时，只撤销本次事件创建的对象和单位。
        bool previousAllowDestroy = Thing.allowDestroyNonDestroyable;
        try
        {
            Thing.allowDestroyNonDestroyable = true;
            foreach (MechBurrowGroundSpawner spawner in spawners)
            {
                if (spawner.ThingToSpawn is Building_MechBurrow burrow)
                    burrow.emergingMechanoids?.Clear();
                if (!spawner.Destroyed)
                    spawner.Destroy();
            }
            foreach (Pawn pawn in pawns)
            {
                if (pawn != null && !pawn.Destroyed)
                    pawn.Destroy();
            }
        }
        finally
        {
            Thing.allowDestroyNonDestroyable = previousAllowDestroy;
        }
    }
}
