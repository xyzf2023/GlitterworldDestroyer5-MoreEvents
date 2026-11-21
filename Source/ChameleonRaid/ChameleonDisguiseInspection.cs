using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseInspection
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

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
        Type simulation = ChameleonRaidDefOf.Mech_Chameleon?.race?.comps?.Select(properties => properties.compClass)
            .FirstOrDefault(type => type?.FullName == "MechFusion.Comp_Chameleon");
        if (simulation?.GetMethod(nameof(ThingComp.CompInspectStringExtra)) is MethodInfo inspectTemplate)
            patch(inspectTemplate, Callback(nameof(BeforeSimulationInspectString)), null);
    }

    private static MethodInfo Callback(string name) => typeof(ChameleonDisguiseInspection).GetMethod(name, PrivateStatic);

    private static bool BeforeSelectionLabel(List<object> selected, Rect rect, ref string __result)
    {
        if (selected.Count != 1 || selected[0] is not Pawn pawn ||
            Hediff_ChameleonDisguise.KindFor(pawn) is not PawnKindDef kind)
            return true;

        using (new TextBlock(GameFont.Medium))
            __result = GenLabel.BestKindLabel(kind, pawn.gender).CapitalizeFirst().Truncate(rect.width);
        return false;
    }

    private static void AfterGroupLabel(Thing thing, ref string __result)
    {
        if (thing is Pawn pawn && Hediff_ChameleonDisguise.KindFor(pawn) is PawnKindDef kind)
            __result = kind.race.label;
    }

    private static void AfterInspectString(Pawn __instance, ref string __result)
    {
        PawnKindDef kind = Hediff_ChameleonDisguise.KindFor(__instance);
        if (kind == null || __result.NullOrEmpty())
            return;

        // 沿用原版生成的派系、任务和战斗状态行，只替换其中出现的机型名称。
        string realKindLabel = GenLabel.BestKindLabel(__instance, mustNoteLifeStage: true);
        string disguiseLabel = GenLabel.BestKindLabel(kind, __instance.gender);
        __result = __result.Replace(realKindLabel, disguiseLabel, StringComparison.OrdinalIgnoreCase);
        if (!string.Equals(realKindLabel, __instance.def.label, StringComparison.OrdinalIgnoreCase))
            __result = __result.Replace(__instance.def.label, kind.race.label, StringComparison.OrdinalIgnoreCase);
    }

    private static void AfterThingInfoCard(ref Thing ___thing, ref Def ___def)
    {
        if (___thing is not Pawn pawn || Hediff_ChameleonDisguise.KindFor(pawn) is not PawnKindDef kind)
            return;

        // 信息卡的标题、图标、说明及统计都从伪装机型的 Def 读取。
        ___thing = null;
        ___def = kind.race;
    }

    private static void AfterVisibleHediffs(Pawn pawn, ref IEnumerable<Hediff> __result)
    {
        // 只过滤闪融施加给魔君的核心和过载，普通伤势和真正的战斗效果仍按原版处理。
        if (Hediff_ChameleonDisguise.KindFor(pawn) != null)
            __result = __result.Where(hediff => hediff.def.defName is not ("Introduction_Chameleon"
                or "MF_SimulatedPersonaCore" or "MF_HighVolumePulseCore" or "MF_LegionShieldCore" or "MF_SimulatedEcologicalCore"
                or "MF_ChameleonDeepPersonaCore" or "MF_ChameleonDeepPulseCore" or "MF_ChameleonDeepLegionCore"
                or "MF_ChameleonDeepEcologicalCore" or "MF_ChameleonDeepOverload"));
    }

    private static bool BeforeSimulationInspectString(ThingComp __instance, ref string __result)
    {
        if (__instance.parent is not Pawn pawn || Hediff_ChameleonDisguise.KindFor(pawn) == null)
            return true;

        __result = null;
        return false;
    }
}
