using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class IncidentWorker_AllDisguisedRaid : IncidentWorker_ChameleonRaidBase
{
    private static readonly Action<Pawn, List<Pawn>> ApplyToRaidAction = Hediff_ChameleonDisguise.ApplyToRaid;

    private readonly record struct SupportedStrategy(RaidStrategyDef Strategy, PawnsArrivalModeDef[] Arrivals);
    private readonly record struct ArrivalChoice(PawnsArrivalModeDef Mode, float Weight);
    private readonly record struct StrategyChoice(RaidStrategyDef Strategy, float Weight, List<ArrivalChoice> Arrivals);

    private static SupportedStrategy[] cachedSupportedStrategies;

    protected override float RaidPointsMultiplier => MoreEventsMod.RaidStrength.allDisguisedRaid;

    private static SupportedStrategy[] GetSupportedStrategies()
    {
        if (cachedSupportedStrategies != null)
            return cachedSupportedStrategies;

        List<RaidStrategyDef> all = DefDatabase<RaidStrategyDef>.AllDefsListForReading;
        List<SupportedStrategy> result = new();
        List<PawnsArrivalModeDef> modes = new();
        for (int i = 0; i < all.Count; i++)
        {
            RaidStrategyDef strategy = all[i];
            if (strategy.arriveModes.NullOrEmpty() || !UsesVanillaGroupGeneration(strategy))
                continue;

            modes.Clear();
            for (int j = 0; j < strategy.arriveModes.Count; j++)
            {
                PawnsArrivalModeDef mode = strategy.arriveModes[j];
                if (IsSupportedArrival(mode))
                    modes.Add(mode);
            }
            if (modes.Count > 0)
                result.Add(new SupportedStrategy(strategy, modes.ToArray()));
        }

        cachedSupportedStrategies = result.ToArray();
        return cachedSupportedStrategies;
    }

    protected override bool TryPrepareStrategy(IncidentParms parms, bool debug, bool select, float groupBasePoints)
    {
        if (ChameleonRaidDefOf.GD5ME_RaidDisguise == null || ChameleonRaidDefOf.GD5ME_ChameleonRaid == null
            || !base.FactionCanBeGroupSource(parms.faction, parms, desperate: debug))
        {
            return false;
        }

        Map map = (Map)parms.target;
        bool isSpace = map.Tile.LayerDef.isSpace;
        SupportedStrategy[] strategies = GetSupportedStrategies();

        if (!select)
        {
            // 仅判定能否触发时命中首个可用策略与到达方式即短路返回，零列表分配。
            for (int i = 0; i < strategies.Length; i++)
            {
                SupportedStrategy entry = strategies[i];
                RaidStrategyDef strategy = entry.Strategy;
                if (!strategy.Worker.CanUseWith(parms, parms.pawnGroupKind))
                    continue;

                float weight = strategy.Worker.SelectionWeightForFaction(map, parms.faction, parms.points);
                if (!float.IsFinite(weight) || weight <= 0f)
                    continue;

                IncidentParms candidate = parms.ShallowCopy();
                candidate.raidStrategy = strategy;
                PawnsArrivalModeDef[] arrivals = entry.Arrivals;
                for (int j = 0; j < arrivals.Length; j++)
                {
                    PawnsArrivalModeDef mode = arrivals[j];
                    if (!mode.Worker.CanUseWith(candidate))
                        continue;

                    float arrivalWeight = mode.Worker.GetSelectionWeight(candidate);
                    if (isSpace)
                        arrivalWeight = Math.Max(arrivalWeight, mode.minSpaceSelectionWeight);

                    if (float.IsFinite(arrivalWeight) && arrivalWeight > 0f && CanGenerateGroup(candidate, mode, groupBasePoints))
                        return true;
                }
            }
            return false;
        }

        List<StrategyChoice> choices = new();
        for (int i = 0; i < strategies.Length; i++)
        {
            SupportedStrategy entry = strategies[i];
            RaidStrategyDef strategy = entry.Strategy;
            if (!strategy.Worker.CanUseWith(parms, parms.pawnGroupKind))
                continue;

            float weight = strategy.Worker.SelectionWeightForFaction(map, parms.faction, parms.points);
            if (!float.IsFinite(weight) || weight <= 0f)
                continue;

            IncidentParms candidate = parms.ShallowCopy();
            candidate.raidStrategy = strategy;
            List<ArrivalChoice> arrivals = null;
            PawnsArrivalModeDef[] supportedModes = entry.Arrivals;
            for (int j = 0; j < supportedModes.Length; j++)
            {
                PawnsArrivalModeDef mode = supportedModes[j];
                if (!mode.Worker.CanUseWith(candidate))
                    continue;

                float arrivalWeight = mode.Worker.GetSelectionWeight(candidate);
                if (isSpace)
                    arrivalWeight = Math.Max(arrivalWeight, mode.minSpaceSelectionWeight);

                if (float.IsFinite(arrivalWeight) && arrivalWeight > 0f && CanGenerateGroup(candidate, mode, groupBasePoints))
                {
                    arrivals ??= new List<ArrivalChoice>(supportedModes.Length);
                    arrivals.Add(new ArrivalChoice(mode, arrivalWeight));
                }
            }

            if (arrivals != null)
                choices.Add(new StrategyChoice(strategy, weight, arrivals));
        }

        // 先按派系权重抽策略，再按到达方式权重抽入口。原版执行沿用这两个结果。
        if (!choices.TryRandomElementByWeight(choice => choice.Weight, out StrategyChoice selected)
            || !selected.Arrivals.TryRandomElementByWeight(arrival => arrival.Weight, out ArrivalChoice selectedArrival))
        {
            return false;
        }

        parms.raidStrategy = selected.Strategy;
        parms.raidArrivalMode = selectedArrival.Mode;
        return parms.raidArrivalMode != PawnsArrivalModeDefOf.EdgeDrop || TryPrepareDropCenter(parms);
    }

    private static bool UsesVanillaGroupGeneration(RaidStrategyDef strategy)
    {
        // 自行生成特殊威胁的策略可能跳过普通编组及到达回调。
        Type workerType = strategy.workerClass;
        return workerType?.GetMethod(nameof(RaidStrategyWorker.TryGenerateThreats), [typeof(IncidentParms)])
                ?.DeclaringType == typeof(RaidStrategyWorker)
            && workerType.GetMethod(nameof(RaidStrategyWorker.SpawnThreats), [typeof(IncidentParms)])
                ?.DeclaringType == typeof(RaidStrategyWorker);
    }

    private static bool IsSupportedArrival(PawnsArrivalModeDef mode)
    {
        return mode != null && (mode == PawnsArrivalModeDefOf.EdgeWalkIn || mode == PawnsArrivalModeDefOf.EdgeDrop);
    }

    private static bool TryPrepareDropCenter(IncidentParms parms)
    {
        Map map = (Map)parms.target;
        // 原版边缘空投找不到理想区域时会返回随机格，确认附近至少有一个合法落点。
        return parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms) && parms.spawnCenter.InBounds(map)
            && DropCellFinder.TryFindDropSpotNear(parms.spawnCenter, map, out _, allowFogged: true, canRoofPunch: true);
    }

    protected override Action<Pawn, List<Pawn>> PrepareDisguises()
    {
        return Hediff_ChameleonDisguise.HasAnyRaidAppearance() ? ApplyToRaidAction : null;
    }

    protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
    {
        return base.GetLetterText(parms, pawns) + "\n\n" + def.letterText;
    }
}
