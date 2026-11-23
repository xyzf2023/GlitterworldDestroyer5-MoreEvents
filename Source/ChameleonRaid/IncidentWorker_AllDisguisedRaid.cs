using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class IncidentWorker_AllDisguisedRaid : IncidentWorker_ChameleonRaidBase
{
    protected override float RaidPointsMultiplier => MoreEventsMod.RaidStrength.allDisguisedRaid;

    private readonly record struct ArrivalChoice(PawnsArrivalModeDef Mode, float Weight);

    private sealed record StrategyChoice(RaidStrategyDef Strategy, float Weight, List<ArrivalChoice> Arrivals);

    protected override bool TryPrepareStrategy(IncidentParms parms, bool debug, bool select, float groupBasePoints)
    {
        if (ChameleonRaidDefOf.GD5ME_RaidDisguise == null || ChameleonRaidDefOf.GD5ME_ChameleonRaid == null
            || !base.FactionCanBeGroupSource(parms.faction, parms, desperate: debug))
        {
            return false;
        }

        IEnumerable<StrategyChoice> choices = GetStrategyChoices(parms, groupBasePoints);
        if (!select)
            return choices.Any();

        // 先按派系权重抽策略，再按到达方式权重抽入口。原版执行沿用这两个结果。
        if (!choices.ToList().TryRandomElementByWeight(choice => choice.Weight, out StrategyChoice selected)
            || !selected.Arrivals.TryRandomElementByWeight(arrival => arrival.Weight, out ArrivalChoice selectedArrival))
        {
            return false;
        }

        parms.raidStrategy = selected.Strategy;
        parms.raidArrivalMode = selectedArrival.Mode;
        return parms.raidArrivalMode != PawnsArrivalModeDefOf.EdgeDrop || TryPrepareDropCenter(parms);
    }

    private static IEnumerable<StrategyChoice> GetStrategyChoices(IncidentParms parms, float groupBasePoints)
    {
        Map map = (Map)parms.target;
        foreach (RaidStrategyDef strategy in DefDatabase<RaidStrategyDef>.AllDefs)
        {
            if (strategy.arriveModes.NullOrEmpty() || !strategy.arriveModes.Any(IsSupportedArrival)
                || !UsesVanillaGroupGeneration(strategy)
                || !strategy.Worker.CanUseWith(parms, parms.pawnGroupKind))
            {
                continue;
            }

            float weight = strategy.Worker.SelectionWeightForFaction(map, parms.faction, parms.points);
            if (!float.IsFinite(weight) || weight <= 0f)
                continue;

            IncidentParms candidate = parms.ShallowCopy();
            candidate.raidStrategy = strategy;
            List<ArrivalChoice> arrivals = [];
            foreach (PawnsArrivalModeDef mode in strategy.arriveModes)
            {
                if (!IsSupportedArrival(mode) || !mode.Worker.CanUseWith(candidate))
                    continue;

                float arrivalWeight = mode.Worker.GetSelectionWeight(candidate);
                if (map.Tile.LayerDef.isSpace)
                    arrivalWeight = Math.Max(arrivalWeight, mode.minSpaceSelectionWeight);

                if (float.IsFinite(arrivalWeight) && arrivalWeight > 0f && CanGenerateGroup(candidate, mode, groupBasePoints))
                    arrivals.Add(new ArrivalChoice(mode, arrivalWeight));
            }

            if (arrivals.Count > 0)
                yield return new StrategyChoice(strategy, weight, arrivals);
        }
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
        List<PawnKindDef> appearances = Hediff_ChameleonDisguise.GetRaidAppearances();
        return appearances.Count == 0 ? null
            : (boss, ordinary) => Hediff_ChameleonDisguise.ApplyToRaid(boss, ordinary, appearances);
    }

    protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
    {
        return base.GetLetterText(parms, pawns) + "\n\n" + def.letterText;
    }
}
