using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

internal static class HostileMechRefitPool
{
    private const string ExpansionPackageId = "qiuci.GD5.Expansion";
    private const string ArrayDefName = "QCWF_MultispectralDetectionArray";

    private sealed record FixedRefitRule(string DefName, string RaceDefName, Func<bool> IsEnabled);

    private static readonly FixedRefitRule[] FixedRefits =
    [
        new("QCWF_TheDemonOfSlaughter", "Mech_tyrant", () => MoreEventsMod.EnableHostileTyrantArmor),
        new("QCWF_MarchRampart", "Mech_march", () => MoreEventsMod.EnableHostileMarchRampart),
        new("QCWF_ElectricCharger", "Mech_CataphractCentipede", () => MoreEventsMod.EnableHostileCentipedeCharger),
        new("QCWF_ClusterCentipede", "Mech_CataphractCentipede", () => MoreEventsMod.EnableHostileCentipedeAntenna)
    ];

    private static readonly HashSet<string> ExcludedDefNames = new(StringComparer.Ordinal)
    {
        "QCWF_TyrantDeepStrataPrism",
        "QCWF_EndlessEnergyReactor",
        "QCWF_SmartHomeModule",
        "QCWF_AuxiliaryAimingElement",
        "QCWF_PrecisionFireControl",
        "QCWF_SurveillanceRadar",
        "QCWF_ArmedCountermeasuresChip",
        "QCWF_PortableReactiveArmor",
        "QCWF_LowPowerThruster"
    };

    private static List<Refit> loadedRefits;

    internal static bool HasArray(Pawn pawn)
    {
        HediffDef array = DefDatabase<HediffDef>.GetNamedSilentFail(ArrayDefName);
        return array != null && pawn.health.hediffSet.HasHediff(array);
    }

    internal static bool Apply(Pawn pawn, bool allowArray)
    {
        List<Refit> refits = loadedRefits ??= ReadRefits();
        foreach (FixedRefitRule rule in FixedRefits)
        {
            if (pawn.def.defName != rule.RaceDefName || !rule.IsEnabled())
                continue;

            foreach (Refit refit in refits)
            {
                if (refit.FixedRule == rule && refit.TryInstall(pawn))
                {
                    break;
                }
            }
        }

        // 专属改件关闭后也不参与随机抽取；同一安装效果只占一个候选名额。
        List<Refit> candidates = new();
        HashSet<HediffDef> effects = new();
        foreach (Refit refit in refits)
        {
            if (refit.FixedRule == null && (allowArray || refit.Effect.defName != ArrayDefName)
                && refit.CanInstall(pawn) && effects.Add(refit.Effect))
            {
                candidates.Add(refit);
            }
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        int remaining = Rand.Range(0, 100) switch
        {
            < 30 => 1,
            < 80 => 2,
            _ => 3
        };
        bool installedArray = false;
        while (remaining > 0 && candidates.Count > 0)
        {
            int index = Rand.Range(0, candidates.Count);
            Refit refit = candidates[index];
            candidates.RemoveAt(index);
            if (refit.TryInstall(pawn))
            {
                remaining--;
                installedArray |= refit.Effect.defName == ArrayDefName;
            }
        }

        return installedArray;
    }

    private static List<Refit> ReadRefits()
    {
        List<Refit> refits = new();
        if (!ModsConfig.IsActive(ExpansionPackageId))
        {
            return refits;
        }

        // 从已加载的闪拓安装组件读取配置，保留 Def 补丁对改件和适用机型的修改。
        Type effectType = GenTypes.GetTypeInAnyAssembly("MK3expand.CompProperties_TargetEffectAffectPawn");
        Type installerType = GenTypes.GetTypeInAnyAssembly("MK3expand.CompTargetEffect_GiveHediffToPlayMech");
        Type targetType = GenTypes.GetTypeInAnyAssembly("MK3expand.CompProperties_ItemTargetable");
        Type recordType = GenTypes.GetTypeInAnyAssembly("MK3expand.HediffCompProperties_ModificationRecord");
        var effectField = effectType?.GetField("hediffDef");
        var wholeBodyField = effectType?.GetField("applyToWholeBody");
        var partField = effectType?.GetField("overrideBodyPartDef");
        var partTagField = effectType?.GetField("overrideBodyPartTag");
        var racesField = targetType?.GetField("avaliableRaces");
        var conflictField = targetType?.GetField("conflictHediff");
        var lootField = recordType?.GetField("modificationThing");
        if (installerType == null || effectField == null || wholeBodyField == null || partField == null
            || partTagField == null || racesField == null || conflictField == null || lootField == null)
        {
            Log.Warning("[GD5 More Events] 无法识别闪拓的机械体改件安装组件，敌方机械体改件不可用。");
            return refits;
        }

        foreach (ThingDef item in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!item.defName.StartsWith("QCWF_", StringComparison.Ordinal) || ExcludedDefNames.Contains(item.defName)
                || !string.Equals(item.modContentPack?.PackageIdPlayerFacing, ExpansionPackageId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CompProperties installation = item.comps?.Find(props => effectType.IsInstanceOfType(props)
                && installerType.IsAssignableFrom(props.compClass));
            CompProperties_Targetable target = item.comps?.Find(targetType.IsInstanceOfType) as CompProperties_Targetable;
            if (installation == null || target == null || effectField.GetValue(installation) is not HediffDef effect
                || ExcludedDefNames.Contains(effect.defName)
                || effect.comps?.Any(props => recordType.IsInstanceOfType(props) && lootField.GetValue(props) is ThingDef) != true)
            {
                continue;
            }

            FixedRefitRule fixedRule = Array.Find(FixedRefits, rule => rule.DefName == item.defName || rule.DefName == effect.defName);
            refits.Add(new Refit(effect, target, racesField.GetValue(target) as List<ThingDef>,
                conflictField.GetValue(target) as HediffDef, wholeBodyField.GetValue(installation) is true,
                partField.GetValue(installation) as BodyPartDef, partTagField.GetValue(installation) as BodyPartTagDef,
                fixedRule));
        }

        return refits;
    }

    private sealed class Refit(HediffDef effect, CompProperties_Targetable target, List<ThingDef> races,
        HediffDef conflict, bool wholeBody, BodyPartDef partDef, BodyPartTagDef partTag, FixedRefitRule fixedRule)
    {
        internal HediffDef Effect => effect;
        internal FixedRefitRule FixedRule => fixedRule;

        internal bool CanInstall(Pawn pawn)
        {
            HediffSet hediffs = pawn.health.hediffSet;
            return (races == null || races.Contains(pawn.def)) && !hediffs.HasHediff(effect)
                && (conflict == null || !hediffs.HasHediff(conflict))
                && (target.cannotHaveHediff == null || !hediffs.HasHediff(target.cannotHaveHediff))
                && (!target.ignoreQuestLodgerPawns || !pawn.IsQuestLodger())
                && (!target.psychicSensitiveTargetsOnly || pawn.GetStatValue(StatDefOf.PsychicSensitivity) > 0f)
                && (!ModsConfig.AnomalyActive || target.mutantFilter == null)
                && ((wholeBody && effect.defaultInstallPart == null) || GetInstallPart(hediffs, random: false) != null);
        }

        internal bool TryInstall(Pawn pawn)
        {
            if (!CanInstall(pawn))
            {
                return false;
            }

            // 直接添加原有改件状态，沿用闪拓的效果、存档和尸体拆件流程。
            BodyPartRecord part = GetInstallPart(pawn.health.hediffSet, random: true);
            pawn.health.AddHediff(effect, part);
            return pawn.health.hediffSet.HasHediff(effect);
        }

        private BodyPartRecord GetInstallPart(HediffSet hediffs, bool random)
        {
            if (!wholeBody)
            {
                if (partDef != null && hediffs.GetBodyPartRecord(partDef) is BodyPartRecord namedPart)
                {
                    return namedPart;
                }

                if (partDef == null && partTag != null)
                {
                    IEnumerable<BodyPartRecord> matchingParts = hediffs.GetNotMissingParts(tag: partTag);
                    BodyPartRecord taggedPart = random ? matchingParts.RandomElementWithFallback() : matchingParts.FirstOrDefault();
                    if (taggedPart != null)
                    {
                        return taggedPart;
                    }
                }
            }

            return effect.defaultInstallPart == null ? null : hediffs.GetBodyPartRecord(effect.defaultInstallPart);
        }
    }
}
