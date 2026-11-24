using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public abstract class IncidentWorker_ChameleonRaidBase : IncidentWorker_RaidEnemy
{
    protected virtual float RaidPointsMultiplier => 1f;

    private static (IncidentParms parms, Action<Pawn, List<Pawn>> applyDisguises) activeRaid;

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        MethodInfo prefix = typeof(IncidentWorker_ChameleonRaidBase).GetMethod(nameof(AddChameleonToArrivals),
            BindingFlags.Static | BindingFlags.NonPublic);
        patch(typeof(PawnsArrivalModeWorker_EdgeWalkIn).GetMethod(nameof(PawnsArrivalModeWorker.Arrive)), prefix, null);
        patch(typeof(PawnsArrivalModeWorker_EdgeDrop).GetMethod(nameof(PawnsArrivalModeWorker.Arrive)), prefix, null);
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
            points = 10000f
        });
    }

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return TryPrepareRaidParms(parms, debug: false, select: false, out _);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        bool debug = Prefs.DevMode && parms is DebugIncidentParms;
        if (activeRaid.parms != null || !TryPrepareRaidParms(parms, debug, select: true, out IncidentParms raidParms)
            || PrepareDisguises() is not { } applyDisguises)
        {
            return false;
        }

        activeRaid = (raidParms, applyDisguises);
        try
        {
            return base.TryExecuteWorker(raidParms);
        }
        finally
        {
            activeRaid = default;
        }
    }

    protected override bool TryResolveRaidFaction(IncidentParms parms)
    {
        return parms.faction is { deactivated: false } faction
            && faction == Faction.OfMechanoids && faction.HostileTo(Faction.OfPlayer);
    }

    private bool TryPrepareRaidParms(IncidentParms parms, bool debug, bool select, out IncidentParms raidParms)
    {
        raidParms = null;
        if (!Hediff_ChameleonDisguise.Available
            || parms.target is not Map map || !map.Tile.Valid
            || (!debug && !map.IsPlayerHome)
            || !float.IsFinite(parms.points) || Faction.OfMechanoids is not Faction faction
            || (parms.faction != null && parms.faction != faction)
            || faction.def.raidsForbidden || faction.def.pawnGroupMakers.NullOrEmpty())
        {
            return false;
        }

        raidParms = parms.ShallowCopy();
        raidParms.faction = faction;
        raidParms.pawnKind = null;
        raidParms.pawnGroupKind = PawnGroupKindDefOf.Combat;
        raidParms.pawnGroups = null;
        raidParms.attackTargets = null;
        raidParms.spawnCenter = IntVec3.Invalid;
        raidParms.raidStrategy = null;
        raidParms.raidArrivalMode = null;
        raidParms.points = parms.points < 0f ? StorytellerUtility.DefaultThreatPointsNow(map) : parms.points;
        if (raidParms.points <= 0f)
            return false;

        // 保留原始点数门槛和策略权重，另按实际生成的点数预检编组。
        float groupBasePoints = raidParms.points * RaidPointsMultiplier;
        if (!float.IsFinite(groupBasePoints) || groupBasePoints <= 0f
            || !TryPrepareStrategy(raidParms, debug, select, groupBasePoints))
        {
            return false;
        }

        raidParms.points = groupBasePoints;
        return true;
    }

    protected abstract bool TryPrepareStrategy(IncidentParms parms, bool debug, bool select, float groupBasePoints);

    protected abstract Action<Pawn, List<Pawn>> PrepareDisguises();

    protected static bool CanGenerateGroup(IncidentParms parms, PawnsArrivalModeDef mode, float groupBasePoints)
    {
        // 使用与原版执行一致的点数基准检查普通编组。
        PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(parms.pawnGroupKind, parms);
        groupParms.points = AdjustedRaidPoints(groupBasePoints, mode, parms.raidStrategy,
            parms.faction, parms.pawnGroupKind, parms.target, parms.raidAgeRestriction);
        if (!float.IsFinite(groupParms.points) || groupParms.points <= 0f)
            return false;

        List<PawnGroupMaker> makers = parms.faction.def.pawnGroupMakers;
        for (int i = 0; i < makers.Count; i++)
        {
            PawnGroupMaker maker = makers[i];
            if (maker.kindDef == groupParms.groupKind && maker.commonality > 0f && maker.CanGenerateFrom(groupParms))
                return true;
        }
        return false;
    }

    private static void AddChameleonToArrivals(List<Pawn> pawns, IncidentParms parms)
    {
        if (activeRaid.parms != parms || activeRaid.applyDisguises is not { } applyDisguises)
            return;

        // 原版已找到入口并成功生成普通队伍，追加后整队将一起入图、收信和编组。
        activeRaid.applyDisguises = null;
        Pawn boss = PawnGenerator.GeneratePawn(new PawnGenerationRequest(ChameleonRaidDefOf.Mech_Chameleon,
            parms.faction, tile: parms.target.Tile, forceGenerateNewPawn: true));
        applyDisguises(boss, pawns);
        pawns.Add(boss);
    }
}

public sealed class IncidentWorker_ChameleonRaid : IncidentWorker_ChameleonRaidBase
{
    private static readonly Action<Pawn, List<Pawn>> ApplyFromRaidAction = Hediff_ChameleonDisguise.ApplyFromRaid;

    protected override float RaidPointsMultiplier => MoreEventsMod.RaidStrength.chameleonRaid;

    protected override bool TryPrepareStrategy(IncidentParms parms, bool debug, bool select, float groupBasePoints)
    {
        parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        Faction faction = parms.faction;
        Map map = (Map)parms.target;
        if (!base.FactionCanBeGroupSource(faction, parms, desperate: true)
            || !parms.raidArrivalMode.Worker.CanUseWith(parms))
        {
            return false;
        }

        // 原版只在随机挑选策略时检查派系权重。机械族对立即进攻的随机权重为零，
        // 本事件已指定该策略，仍遵守派系、地图和正常袭击的最低点数限制。
        RaidStrategyDef strategy = parms.raidStrategy;
        if (faction.def.disallowedRaidStrategies.NotNullAndContains(strategy)
            || IsBlacklistedByMutators(map, strategy)
            || (!strategy.layerWhitelist.NullOrEmpty() && !strategy.layerWhitelist.Contains(map.Tile.LayerDef))
            || strategy.layerBlacklist.NotNullAndContains(map.Tile.LayerDef)
            || (!debug && parms.points < strategy.Worker.MinimumPoints(faction, parms.pawnGroupKind)))
        {
            return false;
        }

        return CanGenerateGroup(parms, parms.raidArrivalMode, groupBasePoints);
    }

    private static bool IsBlacklistedByMutators(Map map, RaidStrategyDef strategy)
    {
        IList<TileMutatorDef> mutators = map.TileInfo.Mutators;
        if (mutators == null)
            return false;

        for (int i = 0; i < mutators.Count; i++)
        {
            if (mutators[i].blacklistedRaidStrategies.NotNullAndContains(strategy))
                return true;
        }
        return false;
    }

    protected override Action<Pawn, List<Pawn>> PrepareDisguises()
    {
        return Hediff_ChameleonDisguise.FindAvailableKind() == null ? null : ApplyFromRaidAction;
    }
}
