using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.ConstructionCrew;

internal static class ConstructionCrewRoster
{
    private const float GuardBudgetBaseWealth = 500000f;
    private const float MinimumGuardPoints = 1200f;
    private const float HeavyGuardWealth = 1000000f;
    private const double MinimumLoadFraction = 0.9;
    private const double TargetLoadFraction = 0.97;
    private const int ComponentsPerWorker = 3;
    private const int PlasteelPerBuilder = 30;
    private const int PlasteelPerTermite = 50;

    internal static bool HasGuards(Map map, Faction hive)
    {
        List<PawnGroupMaker> makers = hive.def.pawnGroupMakers;
        if (makers == null)
            return false;

        float wealth = map.wealthWatcher.WealthTotal;
        double points = GuardPoints(wealth);
        bool allowHeavy = wealth >= HeavyGuardWealth;
        for (int i = 0; i < makers.Count; i++)
        {
            PawnGroupMaker group = makers[i];
            if (group?.kindDef != PawnGroupKindDefOf.Combat || group.options == null
                || !(group.commonality > 0f) || !float.IsFinite(group.commonality)
                || !(points <= group.maxTotalPoints))
                continue;

            List<PawnGenOption> options = group.options;
            for (int j = 0; j < options.Count; j++)
            {
                if (IsEligible(options[j], points, allowHeavy))
                    return true;
            }
        }
        return false;
    }

    internal static string ChooseGuards(Map map, Faction hive, out List<PawnKindDef> guards)
    {
        guards = new();
        float wealth = map.wealthWatcher.WealthTotal;
        double remaining = GuardPoints(wealth);
        if (!EligibleGuardGroups(hive, remaining, wealth >= HeavyGuardWealth)
                .TryRandomElementByWeight(group => group.Weight, out var selectedGroup))
            return "机械巢没有可用的建设队护卫编组。";

        List<PawnGenOption> options = selectedGroup.Options;
        Dictionary<PawnKindDef, int> counts = new();
        int maxGuards = ConstructionCrewRoute.MaxSpawnCells - IncidentWorker_ConstructionCrew.EngineeringMemberCount;
        while (options.TryRandomElementByWeight(option => option.selectionWeight, out PawnGenOption selected))
        {
            // 即使入口周围全是空地也容不下时，结束超低点数机型的抽选。
            if (guards.Count >= maxGuards)
                break;
            PawnKindDef kind = selected.kind;
            guards.Add(kind);
            remaining -= selected.Cost;
            counts.TryGetValue(kind, out int count);
            count++;
            counts[kind] = count;
            options.RemoveAll(option => option.Cost > remaining
                || (option.kind == kind && count >= kind.maxPerGroup)
                || (kind.factionLeader && option.kind.factionLeader));
        }
        return null;
    }

    private static float GuardPoints(float wealth) => MinimumGuardPoints
        * Mathf.Clamp(wealth / GuardBudgetBaseWealth, 1f, 3f);

    private static IEnumerable<(float Weight, List<PawnGenOption> Options)> EligibleGuardGroups(
        Faction hive, double points, bool allowHeavy)
    {
        if (hive.def.pawnGroupMakers == null)
            yield break;

        // 保留派系的编组与兵种权重。工程单位和护卫的预算分开计算。
        foreach (PawnGroupMaker group in hive.def.pawnGroupMakers)
        {
            if (group?.kindDef != PawnGroupKindDefOf.Combat || group.options == null
                || !(group.commonality > 0f) || !float.IsFinite(group.commonality)
                || !(points <= group.maxTotalPoints))
                continue;

            List<PawnGenOption> options = group.options.Where(option => IsEligible(option, points, allowHeavy)).ToList();
            if (options.Count > 0)
                yield return (group.commonality, options);
        }
    }

    private static bool IsEligible(PawnGenOption option, double points, bool allowHeavy)
    {
        // 实际扣不掉点数的 0 成本或异常微小成本机型会让抽取循环失去终止条件。
        if (option?.kind is not PawnKindDef kind || kind.race?.race is not RaceProperties race
            || !race.IsMechanoid || race.doesntMove || !kind.isFighter || kind.isBoss
            || kind.race.defName is "Mech_Termite" or "Mech_Constructoid"
            || !(option.selectionWeight > 0f) || !float.IsFinite(option.selectionWeight)
            || !(option.Cost > 0f && option.Cost <= points))
            return false;

        MechWeightClassDef weight = race.mechWeightClass;
        return weight != null && (weight == MechWeightClassDefOf.Light || weight == MechWeightClassDefOf.Medium
            || (allowHeavy && weight == MechWeightClassDefOf.Heavy))
            && PawnGroupMakerUtility.PawnGenOptionValid(option, null);
    }

    internal static bool TryGiveMaterials(Pawn pawn)
    {
        ThingOwner inventory = pawn.inventory?.innerContainer;
        if (inventory == null)
            return false;

        // 使用原版负重计算，扣除已生成的装备和库存。库存货物会随倒地或死亡按原版流程掉落。
        float capacity = MassUtility.Capacity(pawn);
        float currentMass = MassUtility.GearAndInventoryMass(pawn);
        float componentMass = ThingDefOf.ComponentIndustrial.GetStatValueAbstract(StatDefOf.Mass);
        float plasteelMass = ThingDefOf.Plasteel.GetStatValueAbstract(StatDefOf.Mass);
        if (!(capacity > 0f && componentMass > 0f && plasteelMass > 0f))
            return false;

        int plasteelCount = pawn.kindDef.defName == IncidentWorker_ConstructionCrew.TermiteKindName
            ? PlasteelPerTermite : PlasteelPerBuilder;
        double spaceForSteel = capacity * TargetLoadFraction - currentMass
            - ComponentsPerWorker * (double)componentMass - plasteelCount * (double)plasteelMass;
        int steelCount = PassingGroupSupplies.CountThatFits(ThingDefOf.Steel, spaceForSteel);
        if (steelCount == 0)
            return false;

        // 调用方只给待入场的工程单位装货，发生失败时整队撤回。
        if (!PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.ComponentIndustrial, ComponentsPerWorker)
            || !PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.Plasteel, plasteelCount)
            || !PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.Steel, steelCount))
            return false;

        float loadedMass = MassUtility.GearAndInventoryMass(pawn);
        return loadedMass >= capacity * MinimumLoadFraction && loadedMass <= capacity;
    }
}
