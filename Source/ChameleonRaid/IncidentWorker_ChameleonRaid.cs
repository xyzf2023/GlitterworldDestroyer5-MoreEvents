using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class IncidentWorker_ChameleonRaid : IncidentWorker_RaidEnemy
{
    private const float MinimumWealth = 1000000f;

    private sealed class DebugIncidentParms : IncidentParms
    {
    }

    private static bool arrivalHookRegistered;

    [ThreadStatic]
    private static (IncidentParms parms, PawnKindDef fallbackKind) activeRaid;

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        patch(typeof(PawnsArrivalModeWorker_EdgeWalkIn).GetMethod(nameof(PawnsArrivalModeWorker_EdgeWalkIn.Arrive)),
            typeof(IncidentWorker_ChameleonRaid).GetMethod(nameof(AddChameleonToArrivals),
                BindingFlags.Static | BindingFlags.NonPublic), null);
        arrivalHookRegistered = true;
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
        return TryPrepareRaidParms(parms, debug: false, out _);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        bool debug = Prefs.DevMode && parms is DebugIncidentParms;
        if (activeRaid.parms != null || !TryPrepareRaidParms(parms, debug, out IncidentParms raidParms)
            || Hediff_ChameleonDisguise.FindAvailableKind() is not PawnKindDef fallbackKind)
        {
            return false;
        }

        activeRaid = (raidParms, fallbackKind);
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

    private bool TryPrepareRaidParms(IncidentParms parms, bool debug, out IncidentParms raidParms)
    {
        raidParms = null;
        if (!arrivalHookRegistered || !Hediff_ChameleonDisguise.Available
            || parms.target is not Map map || !map.Tile.Valid
            || (!debug && (!map.IsPlayerHome || map.wealthWatcher.WealthTotal < MinimumWealth))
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
        raidParms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        raidParms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        raidParms.points = parms.points < 0f ? StorytellerUtility.DefaultThreatPointsNow(map) : parms.points;
        if (!float.IsFinite(raidParms.points) || raidParms.points <= 0f
            || !base.FactionCanBeGroupSource(faction, raidParms, desperate: true)
            || !raidParms.raidArrivalMode.Worker.CanUseWith(raidParms))
        {
            return false;
        }

        // 原版只在随机挑选策略时检查派系权重。机械族对立即进攻的随机权重为零，
        // 本事件已指定该策略，仍遵守派系、地图和正常袭击的最低点数限制。
        RaidStrategyDef strategy = raidParms.raidStrategy;
        if (faction.def.disallowedRaidStrategies.NotNullAndContains(strategy)
            || map.TileInfo.Mutators.Any(mutator => mutator.blacklistedRaidStrategies.NotNullAndContains(strategy))
            || (!strategy.layerWhitelist.NullOrEmpty() && !strategy.layerWhitelist.Contains(map.Tile.LayerDef))
            || strategy.layerBlacklist.NotNullAndContains(map.Tile.LayerDef)
            || (!debug && raidParms.points < strategy.Worker.MinimumPoints(faction, raidParms.pawnGroupKind)))
        {
            return false;
        }

        // 用实际有效点数检查普通编组，原版执行时仍从传入的叙事者点数开始计算。
        PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(
            raidParms.pawnGroupKind, raidParms);
        groupParms.points = AdjustedRaidPoints(raidParms.points, raidParms.raidArrivalMode, raidParms.raidStrategy,
            faction, raidParms.pawnGroupKind, map, raidParms.raidAgeRestriction);
        return float.IsFinite(groupParms.points) && groupParms.points > 0f
            && faction.def.pawnGroupMakers.Any(maker => maker.kindDef == groupParms.groupKind
                && maker.commonality > 0f && maker.CanGenerateFrom(groupParms));
    }

    private static void AddChameleonToArrivals(List<Pawn> pawns, IncidentParms parms)
    {
        if (activeRaid.parms != parms || activeRaid.fallbackKind is not PawnKindDef fallbackKind)
            return;

        // 到这一步原版已找到入口并成功生成普通队伍；追加后整队将一起入图、收信和编组。
        activeRaid.fallbackKind = null;
        Pawn boss = PawnGenerator.GeneratePawn(new PawnGenerationRequest(ChameleonRaidDefOf.Mech_Chameleon,
            parms.faction, tile: parms.target.Tile, forceGenerateNewPawn: true));
        Hediff_ChameleonDisguise.ApplyFromRaid(boss, pawns, fallbackKind);
        pawns.Add(boss);
    }
}
