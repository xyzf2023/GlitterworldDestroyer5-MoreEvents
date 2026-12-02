using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME;

internal static class StandardMechRaidGroups
{
    private readonly record struct ArrivalChoice(PawnsArrivalModeDef Mode, float Weight);
    private readonly record struct StrategyChoice(RaidStrategyDef Strategy, float Weight, List<ArrivalChoice> Arrivals);

    private static RaidStrategyDef[] cachedStrategies;

    internal static bool TrySelectStrategy(IncidentParms parms, bool select, float groupBasePoints,
        Predicate<PawnsArrivalModeDef> allowArrival = null)
    {
        Map map = (Map)parms.target;
        bool isSpace = map.Tile.LayerDef.isSpace;
        List<StrategyChoice> choices = select ? new List<StrategyChoice>() : null;
        foreach (RaidStrategyDef strategy in GetStrategies())
        {
            if (!strategy.Worker.CanUseWith(parms, parms.pawnGroupKind))
                continue;

            float weight = strategy.Worker.SelectionWeightForFaction(map, parms.faction, parms.points);
            if (!float.IsFinite(weight) || weight <= 0f)
                continue;

            IncidentParms candidate = parms.ShallowCopy();
            candidate.raidStrategy = strategy;
            List<ArrivalChoice> arrivals = null;
            foreach (PawnsArrivalModeDef mode in strategy.arriveModes)
            {
                if (mode == null || (allowArrival != null && !allowArrival(mode))
                    || (mode.Worker is PawnsArrivalModeWorker_EmergeFromWater && map != Find.CurrentMap)
                    || !mode.Worker.CanUseWith(candidate))
                    continue;

                float arrivalWeight = mode.Worker.GetSelectionWeight(candidate);
                if (isSpace)
                    arrivalWeight = Math.Max(arrivalWeight, mode.minSpaceSelectionWeight);
                if (!float.IsFinite(arrivalWeight) || arrivalWeight <= 0f
                    || !CanGenerateGroup(candidate, mode, groupBasePoints))
                    continue;

                if (!select)
                    return true;
                arrivals ??= new List<ArrivalChoice>();
                arrivals.Add(new ArrivalChoice(mode, arrivalWeight));
            }

            if (arrivals != null)
                choices.Add(new StrategyChoice(strategy, weight, arrivals));
        }

        if (!select || !choices.TryRandomElementByWeight(choice => choice.Weight, out StrategyChoice selected)
            || !selected.Arrivals.TryRandomElementByWeight(arrival => arrival.Weight, out ArrivalChoice selectedArrival))
            return false;

        parms.raidStrategy = selected.Strategy;
        parms.raidArrivalMode = selectedArrival.Mode;
        return true;
    }

    internal static bool CanGenerateGroup(IncidentParms parms, PawnsArrivalModeDef mode, float groupBasePoints)
    {
        // 使用与原版执行一致的点数基准检查普通编组。
        PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(parms.pawnGroupKind, parms);
        groupParms.points = IncidentWorker_Raid.AdjustedRaidPoints(groupBasePoints, mode, parms.raidStrategy,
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

    private static RaidStrategyDef[] GetStrategies()
    {
        if (cachedStrategies != null)
            return cachedStrategies;

        List<RaidStrategyDef> result = new();
        foreach (RaidStrategyDef strategy in DefDatabase<RaidStrategyDef>.AllDefsListForReading)
        {
            if (strategy.arriveModes.NullOrEmpty())
                continue;

            // 自行生成特殊威胁的策略可能跳过普通编组及到达回调。
            Type workerType = strategy.workerClass;
            if (workerType?.GetMethod(nameof(RaidStrategyWorker.TryGenerateThreats), [typeof(IncidentParms)])
                    ?.DeclaringType == typeof(RaidStrategyWorker)
                && workerType.GetMethod(nameof(RaidStrategyWorker.SpawnThreats), [typeof(IncidentParms)])
                    ?.DeclaringType == typeof(RaidStrategyWorker))
                result.Add(strategy);
        }
        return cachedStrategies = result.ToArray();
    }
}
