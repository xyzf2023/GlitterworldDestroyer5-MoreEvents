using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using xyzf.GD5ME.ChameleonRaid;

namespace xyzf.GD5ME.HostileMechRefits;

internal static class HostileMechRefitPool
{
    internal const string ExpansionPackageId = "qiuci.GD5.Expansion";
    private const string ArrayDefName = "QCWF_MultispectralDetectionArray";

    internal const string TyrantArmorId = "QCWF_TheDemonOfSlaughter";
    internal const string MarchRampartId = "QCWF_MarchRampart";
    internal const string CentipedeChargerId = "QCWF_ElectricCharger";
    internal const string CentipedeAntennaId = "QCWF_ClusterCentipede";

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
        "QCWF_LowPowerThruster",
        "MAP_SunEnergyCouplingBridge",
        "MAP_JusticeCombatAnalysisCore"
    };

    private sealed record Catalog(IReadOnlyList<Refit> Allowed, IReadOnlyList<Def> Blacklisted);
    private readonly record struct WeightedRefit(Refit Refit, int Weight);

    private static Catalog loadedCatalog;
    private static Catalog LoadedCatalog => loadedCatalog ??= ReadCatalog();

    internal static IReadOnlyList<Refit> Allowed => LoadedCatalog.Allowed;
    internal static IReadOnlyList<Def> Blacklisted => LoadedCatalog.Blacklisted;
    internal static void InvalidateCatalog() => loadedCatalog = null;

    internal static int OptionalCount(HostileRefitSettings settings) =>
        Allowed.Count(refit => GetMode(settings, refit) == RefitMode.Optional && settings.GetItemWeight(refit.Id) > 0);

    internal static bool HasArray(Pawn pawn)
    {
        HediffDef array = DefDatabase<HediffDef>.GetNamedSilentFail(ArrayDefName);
        return array != null && pawn.health.hediffSet.HasHediff(array);
    }

    internal static bool Apply(Pawn pawn, bool allowArray)
    {
        HostileRefitSettings settings = MoreEventsMod.HostileRefits;
        var candidates = new List<WeightedRefit>();
        bool installedArray = false;
        foreach (Refit refit in Allowed)
        {
            switch (GetMode(settings, refit))
            {
                case RefitMode.Guaranteed:
                    if (refit.TryInstall(pawn, allowArray && !installedArray))
                        installedArray |= refit.IsArray;
                    break;
                case RefitMode.Optional:
                    int weight = settings.GetItemWeight(refit.Id);
                    if (weight > 0)
                        candidates.Add(new WeightedRefit(refit, weight));
                    break;
            }
        }

        // 先使用全局可选效果数量抽取目标，再按本机体实际能安装的效果限制数量。
        int remaining = settings.RollCount(candidates.Count);
        if (remaining == 0)
            return installedArray;

        candidates.RemoveAll(candidate => !candidate.Refit.CanInstall(pawn, allowArray && !installedArray));
        remaining = Math.Min(remaining, candidates.Count);

        ulong total = 0;
        foreach (WeightedRefit candidate in candidates)
            total += (ulong)candidate.Weight;

        while (remaining > 0 && candidates.Count > 0)
        {
            ulong ticket = HostileRefitRandom.Below(total);
            int index = 0;
            while (ticket >= (ulong)candidates[index].Weight)
            {
                ticket -= (ulong)candidates[index].Weight;
                index++;
            }

            WeightedRefit candidate = candidates[index];
            candidates.RemoveAt(index);
            total -= (ulong)candidate.Weight;
            if (candidate.Refit.TryInstall(pawn, allowArray && !installedArray))
            {
                remaining--;
                installedArray |= candidate.Refit.IsArray;
            }
        }

        return installedArray;
    }

    private static RefitMode GetMode(HostileRefitSettings settings, Refit refit) =>
        refit.IsSpecial ? settings.GetMode(refit.Id) : RefitMode.Optional;

    private static string SpecialRace(string defName) => defName switch
    {
        TyrantArmorId => "Mech_tyrant",
        MarchRampartId => "Mech_march",
        CentipedeChargerId or CentipedeAntennaId => "Mech_CataphractCentipede",
        "MF_SeedreaperContainmentExpansion" or "MF_SeedreaperDigestiveOverdrive" or "MF_SeedreaperCorpseLauncher"
            when ModsConfig.IsActive(ChameleonRaidDefOf.FusionPackageId) => "Mech_SeedreaperLeviathan",
        _ => null
    };

    private static Catalog ReadCatalog()
    {
        IReadOnlyList<Def> blacklisted = ExcludedDefNames.Select(name =>
            (Def)DefDatabase<ThingDef>.GetNamedSilentFail(name) ?? DefDatabase<HediffDef>.GetNamedSilentFail(name))
            .Where(def => def != null).ToList().AsReadOnly();
        if (!ModsConfig.IsActive(ExpansionPackageId))
            return new Catalog([], blacklisted);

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
            Log.Warning("[GD5 More Events] 无法识别闪拓的机械族改件安装组件，敌方机械族改件不可用。");
            return new Catalog([], blacklisted);
        }

        var installersByEffect = new Dictionary<HediffDef, List<Installer>>();
        foreach (ThingDef item in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!item.HasModExtension<HostileRefitPart>() || ExcludedDefNames.Contains(item.defName))
                continue;

            CompProperties installation = item.comps?.Find(props => effectType.IsInstanceOfType(props)
                && installerType.IsAssignableFrom(props.compClass));
            CompProperties_Targetable target = item.comps?.Find(targetType.IsInstanceOfType) as CompProperties_Targetable;
            // 第三方改件可以不提供拆卸返还；已声明返还组件的改件应有有效的返还物品。
            if (installation == null || target == null || effectField.GetValue(installation) is not HediffDef effect
                || ExcludedDefNames.Contains(effect.defName)
                || effect.comps?.Any(props => recordType.IsInstanceOfType(props) && lootField.GetValue(props) is not ThingDef) == true)
                continue;

            if (!installersByEffect.TryGetValue(effect, out List<Installer> installers))
            {
                installers = new List<Installer>();
                installersByEffect.Add(effect, installers);
            }

            installers.Add(new Installer(item, target, racesField.GetValue(target) as List<ThingDef>,
                conflictField.GetValue(target) as HediffDef, wholeBodyField.GetValue(installation) is true,
                partField.GetValue(installation) as BodyPartDef, partTagField.GetValue(installation) as BodyPartTagDef,
                SpecialRace(item.defName)));
        }

        var allowed = installersByEffect.Select(entry => new Refit(entry.Key, entry.Value))
            .OrderByDescending(refit => refit.IsSpecial).ToList().AsReadOnly();
        return new Catalog(allowed, blacklisted);
    }

    internal sealed class Refit(HediffDef effect, List<Installer> installers)
    {
        private readonly string effectRace = SpecialRace(effect.defName);
        private readonly string[] installerRaces = installers.Select(installer => installer.Race)
            .Where(race => race != null).Distinct(StringComparer.Ordinal).ToArray();

        internal string Id => effect.defName;
        internal string Label => string.IsNullOrEmpty(effect.label) ? Id : effect.LabelCap.ToString();
        internal ThingDef ItemDef => installers[0].ItemDef;
        internal bool IsSpecial => effectRace != null || installerRaces.Length > 0;
        internal bool IsArray => Id == ArrayDefName;

        internal bool CanInstall(Pawn pawn, bool allowArray) => CanTarget(pawn, allowArray)
            && installers.Any(installer => installer.TryGetPart(pawn, effect, random: false, out _));

        internal bool TryInstall(Pawn pawn, bool allowArray)
        {
            if (!CanTarget(pawn, allowArray))
                return false;

            foreach (Installer installer in installers)
            {
                if (!installer.TryGetPart(pawn, effect, random: true, out BodyPartRecord part))
                    continue;

                // 直接添加原有改件状态，沿用闪拓的效果、存档和尸体拆件流程。
                pawn.health.AddHediff(effect, part);
                if (pawn.health.hediffSet.HasHediff(effect))
                    return true;
                if (pawn.Dead)
                    return false;
            }

            return false;
        }

        private bool CanTarget(Pawn pawn, bool allowArray)
        {
            if (pawn.Dead || (IsArray && !allowArray) || pawn.health.hediffSet.HasHediff(effect))
                return false;

            // 安装器可以有不同的部位和冲突条件，但同一专属效果始终保留固有机型限制。
            string race = pawn.def.defName;
            return effectRace != null ? race == effectRace : installerRaces.Length == 0 || installerRaces.Contains(race);
        }
    }

    internal sealed class Installer(ThingDef item, CompProperties_Targetable target, List<ThingDef> races, HediffDef conflict,
        bool wholeBody, BodyPartDef partDef, BodyPartTagDef partTag, string race)
    {
        internal ThingDef ItemDef => item;
        internal string Race => race;

        internal bool TryGetPart(Pawn pawn, HediffDef effect, bool random, out BodyPartRecord part)
        {
            part = null;
            HediffSet hediffs = pawn.health.hediffSet;
            if ((race != null && race != pawn.def.defName) || (races != null && !races.Contains(pawn.def))
                || (conflict != null && hediffs.HasHediff(conflict))
                || (target.cannotHaveHediff != null && hediffs.HasHediff(target.cannotHaveHediff))
                || (target.ignoreQuestLodgerPawns && pawn.IsQuestLodger())
                || (target.psychicSensitiveTargetsOnly && pawn.GetStatValue(StatDefOf.PsychicSensitivity) <= 0f)
                || (ModsConfig.AnomalyActive && target.mutantFilter != null))
                return false;

            if (!wholeBody)
            {
                if (partDef != null)
                {
                    part = hediffs.GetBodyPartRecord(partDef);
                }
                else if (partTag != null)
                {
                    IEnumerable<BodyPartRecord> matches = hediffs.GetNotMissingParts(tag: partTag);
                    part = random ? matches.RandomElementWithFallback() : matches.FirstOrDefault();
                }
            }

            if (effect.defaultInstallPart != null)
                part ??= hediffs.GetBodyPartRecord(effect.defaultInstallPart);

            return part != null || (wholeBody && effect.defaultInstallPart == null);
        }
    }
}
