using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseInspection
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly string[] HiddenSimulationHediffNames =
    [
        "Introduction_Chameleon",
        "MF_SimulatedPersonaCore",
        "MF_HighVolumePulseCore",
        "MF_LegionShieldCore",
        "MF_SimulatedEcologicalCore",
        "MF_ChameleonDeepPersonaCore",
        "MF_ChameleonDeepPulseCore",
        "MF_ChameleonDeepLegionCore",
        "MF_ChameleonDeepEcologicalCore",
        "MF_ChameleonDeepOverload"
    ];

    private static HashSet<HediffDef> hiddenSimulationHediffs;
    private static bool hiddenHediffsResolved;

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        patch(typeof(InspectPaneUtility).GetMethod(nameof(InspectPaneUtility.AdjustedLabelFor)),
            Callback(nameof(BeforeSelectionLabel)), null);
        patch(typeof(InspectPaneUtility).GetMethod("PluralLabelFor", PrivateStatic),
            null, Callback(nameof(AfterGroupLabel)));
        patch(typeof(Pawn).GetMethod(nameof(Pawn.GetInspectString)), null, Callback(nameof(AfterInspectString)));
        patch(typeof(Dialog_InfoCard).GetConstructor([typeof(Thing), typeof(Precept_ThingStyle)]),
            null, Callback(nameof(AfterThingInfoCard)));
        patch(typeof(HealthCardUtility).GetMethod("VisibleHediffs", PrivateStatic),
            null, Callback(nameof(AfterVisibleHediffs)));

        // 从已加载的魔君定义取得闪融组件类型，避免对可选模组的程序集建立编译依赖。
        List<CompProperties> comps = ChameleonRaidDefOf.Mech_Chameleon?.race?.comps;
        if (comps == null)
            return;

        for (int i = 0; i < comps.Count; i++)
        {
            Type compType = comps[i]?.compClass;
            if (compType?.FullName == "MechFusion.Comp_Chameleon")
            {
                if (compType.GetMethod(nameof(ThingComp.CompInspectStringExtra)) is MethodInfo inspectTemplate)
                    patch(inspectTemplate, Callback(nameof(BeforeSimulationInspectString)), null);
                break;
            }
        }
    }

    private static MethodInfo Callback(string name) => typeof(ChameleonDisguiseInspection).GetMethod(name, PrivateStatic);

    private static HashSet<HediffDef> GetHiddenSimulationHediffs()
    {
        if (!hiddenHediffsResolved)
        {
            hiddenHediffsResolved = true;
            for (int i = 0; i < HiddenSimulationHediffNames.Length; i++)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(HiddenSimulationHediffNames[i]);
                if (def != null)
                {
                    hiddenSimulationHediffs ??= new HashSet<HediffDef>();
                    hiddenSimulationHediffs.Add(def);
                }
            }
        }
        return hiddenSimulationHediffs;
    }

    private static bool BeforeSelectionLabel(List<object> selected, Rect rect, ref string __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive
            || selected.Count != 1 || selected[0] is not Pawn pawn
            || Hediff_ChameleonDisguise.KindFor(pawn) is not PawnKindDef kind)
        {
            return true;
        }

        using (new TextBlock(GameFont.Medium))
            __result = GenLabel.BestKindLabel(kind, pawn.gender).CapitalizeFirst().Truncate(rect.width);
        return false;
    }

    private static void AfterGroupLabel(Thing thing, ref string __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive)
            return;

        if (thing is Pawn pawn && Hediff_ChameleonDisguise.KindFor(pawn) is PawnKindDef kind)
            __result = kind.race.label;
    }

    private static void AfterInspectString(Pawn __instance, ref string __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive)
            return;

        Hediff_ChameleonDisguise disguise = Hediff_ChameleonDisguise.For(__instance);
        if (disguise == null)
            return;

        PawnKindDef kind = disguise.DisguiseKind;
        if (!__result.NullOrEmpty())
        {
            // 沿用原版生成的派系、任务和战斗状态行，只替换其中出现的机型名称。
            string realKindLabel = GenLabel.BestKindLabel(__instance, mustNoteLifeStage: true);
            string disguiseLabel = GenLabel.BestKindLabel(kind, __instance.gender);
            __result = __result.Replace(realKindLabel, disguiseLabel, StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(realKindLabel, __instance.def.label, StringComparison.OrdinalIgnoreCase))
                __result = __result.Replace(__instance.def.label, kind.race.label, StringComparison.OrdinalIgnoreCase);
        }

        // 合并原在 ChameleonDisguiseWeaponUI 中的装备行替换，减少重复 Postfix 与字典查找。
        ChameleonDisguiseWeaponUI.ApplyDisguisedEquipmentInspectLine(disguise, ref __result);
    }

    private static void AfterThingInfoCard(ref Thing ___thing, ref Def ___def)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive)
            return;

        if (___thing is not Pawn pawn || Hediff_ChameleonDisguise.KindFor(pawn) is not PawnKindDef kind)
            return;

        // 信息卡的标题、图标、说明及统计都从伪装机型的 Def 读取。
        ___thing = null;
        ___def = kind.race;
    }

    private static void AfterVisibleHediffs(Pawn pawn, ref IEnumerable<Hediff> __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || pawn == null)
            return;

        // 只过滤闪融施加给魔君的核心和过载，普通伤势、真正战斗效果与非魔君机械体均按原版处理。
        if (pawn.def != ChameleonRaidDefOf.Mech_Chameleon?.race || Hediff_ChameleonDisguise.For(pawn) == null)
            return;

        HashSet<HediffDef> hidden = GetHiddenSimulationHediffs();
        if (hidden == null)
            return;

        __result = FilterHiddenHediffs(__result, hidden);
    }

    private static IEnumerable<Hediff> FilterHiddenHediffs(IEnumerable<Hediff> source, HashSet<HediffDef> hidden)
    {
        foreach (Hediff hediff in source)
        {
            if (!hidden.Contains(hediff.def))
                yield return hediff;
        }
    }

    private static bool BeforeSimulationInspectString(ThingComp __instance, ref string __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive)
            return true;

        if (__instance.parent is not Pawn pawn || Hediff_ChameleonDisguise.For(pawn) == null)
            return true;

        __result = null;
        return false;
    }
}
