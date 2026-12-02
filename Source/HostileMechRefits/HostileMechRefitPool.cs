using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using xyzf.GD5ME.ChameleonRaid;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class HostileRefitPart : DefModExtension
{
}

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
        "QCWF_HeavyExoskeletonArmor",
        "QCWF_LowPowerThruster",
        "MAP_SunEnergyCouplingBridge",
        "MAP_JusticeCombatAnalysisCore"
    };

    private sealed record Catalog(IReadOnlyList<Refit> Allowed, IReadOnlyList<Def> Blacklisted, HediffDef ArrayHediff);
    private readonly record struct WeightedRefit(Refit Refit, int Weight);

    private static Catalog loadedCatalog;
    private static Catalog LoadedCatalog => loadedCatalog ??= ReadCatalog();

    internal static IReadOnlyList<Refit> Allowed => LoadedCatalog.Allowed;
    internal static IReadOnlyList<Def> Blacklisted => LoadedCatalog.Blacklisted;

    internal static int OptionalCount(HostileRefitSettings settings)
    {
        IReadOnlyList<Refit> allowed = Allowed;
        int count = 0;
        for (int i = 0; i < allowed.Count; i++)
        {
            Refit refit = allowed[i];
            var (mode, weight) = settings.GetEffectiveSetting(refit.Id, refit.IsSpecial);
            if (mode == RefitMode.Optional && weight > 0)
                count++;
        }
        return count;
    }

    internal static bool HasArray(Pawn pawn)
    {
        HediffDef array = LoadedCatalog.ArrayHediff;
        return array != null && pawn.health.hediffSet.HasHediff(array);
    }

    internal static bool Apply(Pawn pawn, bool allowArray)
    {
        HostileRefitSettings settings = MoreEventsMod.HostileRefits;
        IReadOnlyList<Refit> allowed = Allowed;
        var candidates = new List<WeightedRefit>(allowed.Count);
        bool installedArray = false;
        for (int i = 0; i < allowed.Count; i++)
        {
            Refit refit = allowed[i];
            var (mode, weight) = settings.GetEffectiveSetting(refit.Id, refit.IsSpecial);
            if (mode == RefitMode.Guaranteed)
            {
                if (refit.TryInstall(pawn, allowArray && !installedArray))
                    installedArray |= refit.IsArray;
            }
            else if (mode == RefitMode.Optional && weight > 0)
            {
                candidates.Add(new WeightedRefit(refit, weight));
            }
        }

        // 先使用全局可选效果数量抽取目标，再按本机体实际能安装的效果限制数量。
        int remaining = settings.RollCount(candidates.Count);
        if (remaining == 0)
            return installedArray;

        bool canArrayNow = allowArray && !installedArray;
        int write = 0;
        double total = 0d;
        for (int i = 0; i < candidates.Count; i++)
        {
            WeightedRefit candidate = candidates[i];
            if (!candidate.Refit.CanInstall(pawn, canArrayNow))
                continue;
            candidates[write++] = candidate;
            total += candidate.Weight;
        }
        if (write < candidates.Count)
            candidates.RemoveRange(write, candidates.Count - write);

        remaining = Math.Min(remaining, candidates.Count);

        while (remaining > 0 && candidates.Count > 0 && total > 0d)
        {
            double ticket = Rand.Value * total;
            int index = candidates.Count - 1;
            double acc = 0d;
            for (int i = 0; i < candidates.Count; i++)
            {
                acc += candidates[i].Weight;
                if (ticket < acc)
                {
                    index = i;
                    break;
                }
            }

            WeightedRefit candidate = candidates[index];
            // 末尾交换替代 RemoveAt，避免线性搬移列表元素。
            int last = candidates.Count - 1;
            candidates[index] = candidates[last];
            candidates.RemoveAt(last);
            total -= candidate.Weight;

            if (candidate.Refit.TryInstall(pawn, allowArray && !installedArray))
            {
                remaining--;
                installedArray |= candidate.Refit.IsArray;
            }
        }

        return installedArray;
    }

    private static string SpecialRace(string defName, bool fusionActive) => defName switch
    {
        TyrantArmorId => "Mech_tyrant",
        MarchRampartId => "Mech_march",
        CentipedeChargerId or CentipedeAntennaId => "Mech_CataphractCentipede",
        "MF_SeedreaperContainmentExpansion" or "MF_SeedreaperDigestiveOverdrive" or "MF_SeedreaperCorpseLauncher"
            when fusionActive => "Mech_SeedreaperLeviathan",
        _ => null
    };

    private static Catalog ReadCatalog()
    {
        if (!MoreEventsMod.HostileMechRefitsAvailable)
            return new Catalog([], Array.Empty<Def>(), null);

        List<Def> blacklistedList = new(ExcludedDefNames.Count);
        foreach (string name in ExcludedDefNames)
        {
            Def def = (Def)DefDatabase<ThingDef>.GetNamedSilentFail(name) ?? DefDatabase<HediffDef>.GetNamedSilentFail(name);
            if (def != null)
                blacklistedList.Add(def);
        }
        IReadOnlyList<Def> blacklisted = blacklistedList.AsReadOnly();
        HediffDef arrayHediff = DefDatabase<HediffDef>.GetNamedSilentFail(ArrayDefName);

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
            Log.Warning("[GD5ME]无法识别闪拓的机械族改件安装组件，敌方机械族改件不可用。");
            return new Catalog([], blacklisted, arrayHediff);
        }

        bool fusionActive = ModsConfig.IsActive(ChameleonRaidDefOf.FusionPackageId);
        var installersByEffect = new Dictionary<HediffDef, List<Installer>>();
        List<ThingDef> allThings = DefDatabase<ThingDef>.AllDefsListForReading;
        for (int i = 0; i < allThings.Count; i++)
        {
            ThingDef item = allThings[i];
            if (!item.HasModExtension<HostileRefitPart>() || ExcludedDefNames.Contains(item.defName))
                continue;

            CompProperties installation = null;
            CompProperties_Targetable target = null;
            List<CompProperties> comps = item.comps;
            if (comps != null)
            {
                for (int j = 0; j < comps.Count; j++)
                {
                    CompProperties props = comps[j];
                    if (installation == null && effectType.IsInstanceOfType(props)
                        && installerType.IsAssignableFrom(props.compClass))
                    {
                        installation = props;
                    }
                    if (target == null && targetType.IsInstanceOfType(props))
                        target = props as CompProperties_Targetable;
                }
            }

            // 第三方改件可以不提供拆卸返还；已声明返还组件的改件应有有效的返还物品。
            if (installation == null || target == null || effectField.GetValue(installation) is not HediffDef effect
                || ExcludedDefNames.Contains(effect.defName)
                || HasInvalidLootRecord(effect, recordType, lootField))
            {
                continue;
            }

            if (!installersByEffect.TryGetValue(effect, out List<Installer> installers))
            {
                installers = new List<Installer>();
                installersByEffect.Add(effect, installers);
            }

            string specialRaceName = SpecialRace(item.defName, fusionActive);
            ThingDef specialRaceDef = specialRaceName != null
                ? DefDatabase<ThingDef>.GetNamedSilentFail(specialRaceName) : null;
            installers.Add(new Installer(item, target, racesField.GetValue(target) as List<ThingDef>,
                conflictField.GetValue(target) as HediffDef, wholeBodyField.GetValue(installation) is true,
                partField.GetValue(installation) as BodyPartDef, partTagField.GetValue(installation) as BodyPartTagDef,
                specialRaceName != null, specialRaceDef));
        }

        var allowed = installersByEffect.Select(entry => new Refit(entry.Key, entry.Value, fusionActive))
            .OrderByDescending(refit => refit.IsSpecial).ToList().AsReadOnly();
        return new Catalog(allowed, blacklisted, arrayHediff);
    }

    private static bool HasInvalidLootRecord(HediffDef effect, Type recordType, System.Reflection.FieldInfo lootField)
    {
        List<HediffCompProperties> comps = effect.comps;
        if (comps == null)
            return false;
        for (int i = 0; i < comps.Count; i++)
        {
            HediffCompProperties props = comps[i];
            if (recordType.IsInstanceOfType(props) && lootField.GetValue(props) is not ThingDef)
                return true;
        }
        return false;
    }

    internal sealed class Refit
    {
        private readonly HediffDef effect;
        private readonly List<Installer> installers;
        private readonly bool hasEffectRace;
        private readonly ThingDef effectRaceDef;
        private readonly bool hasInstallerRaces;
        private readonly ThingDef[] installerRaceDefs;

        internal string Id { get; }
        internal string Label { get; }
        internal ThingDef ItemDef => installers[0].ItemDef;
        internal bool IsSpecial => hasEffectRace || hasInstallerRaces;
        internal bool IsArray { get; }

        internal Refit(HediffDef effect, List<Installer> installers, bool fusionActive)
        {
            this.effect = effect;
            this.installers = installers;
            Id = effect.defName;
            Label = string.IsNullOrEmpty(effect.label) ? Id : effect.LabelCap.ToString();
            IsArray = Id == ArrayDefName;

            string effectRaceName = SpecialRace(effect.defName, fusionActive);
            if (effectRaceName != null)
            {
                hasEffectRace = true;
                effectRaceDef = DefDatabase<ThingDef>.GetNamedSilentFail(effectRaceName);
            }

            List<ThingDef> distinctRaces = null;
            for (int i = 0; i < installers.Count; i++)
            {
                Installer installer = installers[i];
                if (!installer.HasSpecialRace)
                    continue;
                hasInstallerRaces = true;
                if (installer.SpecialRaceDef != null)
                {
                    distinctRaces ??= new List<ThingDef>();
                    if (!distinctRaces.Contains(installer.SpecialRaceDef))
                        distinctRaces.Add(installer.SpecialRaceDef);
                }
            }
            installerRaceDefs = distinctRaces != null ? distinctRaces.ToArray() : Array.Empty<ThingDef>();
        }

        internal bool CanInstall(Pawn pawn, bool allowArray)
        {
            if (!CanTarget(pawn, allowArray))
                return false;

            for (int i = 0; i < installers.Count; i++)
            {
                if (installers[i].TryGetPart(pawn, effect, random: false, out _))
                    return true;
            }
            return false;
        }

        internal bool TryInstall(Pawn pawn, bool allowArray)
        {
            if (!CanTarget(pawn, allowArray))
                return false;

            for (int i = 0; i < installers.Count; i++)
            {
                if (!installers[i].TryGetPart(pawn, effect, random: true, out BodyPartRecord part))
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
            ThingDef race = pawn.def;
            if (hasEffectRace)
                return race == effectRaceDef;
            if (!hasInstallerRaces)
                return true;

            for (int i = 0; i < installerRaceDefs.Length; i++)
            {
                if (installerRaceDefs[i] == race)
                    return true;
            }
            return false;
        }
    }

    internal sealed class Installer(ThingDef item, CompProperties_Targetable target, List<ThingDef> races, HediffDef conflict,
        bool wholeBody, BodyPartDef partDef, BodyPartTagDef partTag, bool hasSpecialRace, ThingDef specialRaceDef)
    {
        internal ThingDef ItemDef => item;
        internal bool HasSpecialRace => hasSpecialRace;
        internal ThingDef SpecialRaceDef => specialRaceDef;

        internal bool TryGetPart(Pawn pawn, HediffDef effect, bool random, out BodyPartRecord part)
        {
            part = null;
            HediffSet hediffs = pawn.health.hediffSet;
            if ((hasSpecialRace && pawn.def != specialRaceDef)
                || (races != null && !races.Contains(pawn.def))
                || (conflict != null && hediffs.HasHediff(conflict))
                || (target.cannotHaveHediff != null && hediffs.HasHediff(target.cannotHaveHediff))
                || (target.psychicSensitiveTargetsOnly && pawn.GetStatValue(StatDefOf.PsychicSensitivity) <= 0f))
            {
                return false;
            }

            if (!wholeBody)
            {
                if (partDef != null)
                {
                    part = hediffs.GetBodyPartRecord(partDef);
                }
                else if (partTag != null)
                {
                    if (!random)
                    {
                        foreach (BodyPartRecord match in hediffs.GetNotMissingParts(tag: partTag))
                        {
                            part = match;
                            break;
                        }
                    }
                    else
                    {
                        // 蓄水池抽样：单遍等概率抽取，无需构造中间列表。
                        int seen = 0;
                        foreach (BodyPartRecord match in hediffs.GetNotMissingParts(tag: partTag))
                        {
                            seen++;
                            if (Rand.Range(0, seen) == 0)
                                part = match;
                        }
                    }
                }
            }

            if (effect.defaultInstallPart != null)
                part ??= hediffs.GetBodyPartRecord(effect.defaultInstallPart);

            return part != null || (wholeBody && effect.defaultInstallPart == null);
        }
    }
}
