using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandMapVisibility
{
    static LastStandMapVisibility()
    {
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo Callback(string name) => typeof(LastStandMapVisibility).GetMethod(name, callbacks);
        HarmonyHelper.Patch(typeof(ColonistBar).GetMethod("CheckRecacheEntries", BindingFlags.NonPublic | BindingFlags.Instance),
            transpiler: Callback(nameof(CreateColonistBarTranspiler)));
        HarmonyHelper.Patch(typeof(Game).GetProperty(nameof(Game.CurrentMap)).SetMethod, Callback(nameof(CanSelectMap)));
        HarmonyHelper.Patch(typeof(Storyteller).GetProperty(nameof(Storyteller.AllIncidentTargets)).GetMethod,
            postfix: Callback(nameof(FilterIncidentTargets)));
        HarmonyHelper.Patch(typeof(LetterStack).GetMethod(nameof(LetterStack.ReceiveLetter),
            [typeof(Letter), typeof(string), typeof(int), typeof(bool)]), Callback(nameof(CanShowLetter)));
        HarmonyHelper.Patch(typeof(Messages).GetMethod(nameof(Messages.Message), [typeof(Message), typeof(bool)]),
            Callback(nameof(CanShowMessage)));
    }

    private static bool Hidden(Map map) => LastStandEnvironment.IsBackgroundMap(map);
    private static bool CanSelectMap(Map value) => !LastStandEnvironment.HasActiveBackground || !Hidden(value) || LastStandPlayerArrival.IsGravshipLandingMap(value);

    private static void FilterIncidentTargets(List<IIncidentTarget> __result)
    {
        if (LastStandEnvironment.HasActiveBackground)
            __result.RemoveAll(static target => target is Map map && Hidden(map));
    }

    // 地点信件仍然可见；只隐藏能让玩家看到未到访地图内部的战斗通知。
    private static bool CanShowLetter(Letter let) => !LastStandEnvironment.HasActiveBackground || let == null || !OnlyHiddenCells(let.lookTargets);
    private static bool CanShowMessage(Message msg) => !LastStandEnvironment.HasActiveBackground || msg == null || !OnlyHiddenCells(msg.lookTargets);

    private static bool OnlyHiddenCells(LookTargets lookTargets)
    {
        if (lookTargets?.targets is not { Count: > 0 } targets)
            return false;
        foreach (GlobalTargetInfo target in targets)
            if (target.WorldObject != null || !Hidden(target.Map))
                return false;
        return true;
    }

    // Harmony 保存工厂方法，每次重建补丁时由工厂绑定实际的指令类型。
    private static MethodInfo CreateColonistBarTranspiler(MethodBase original)
    {
        MethodInfo transpiler = typeof(LastStandMapVisibility).GetMethod(nameof(FilterColonistBarInput),
            BindingFlags.Static | BindingFlags.NonPublic);
        return transpiler.MakeGenericMethod(HarmonyHelper.InstructionType);
    }

    // 原版会为零殖民者的地图也创建可点击的空头像。仅替换殖民者栏的输入，保留地图的原版 Tick 和存档。
    private static IEnumerable<T> FilterColonistBarInput<T>(IEnumerable<T> instructions)
    {
        MethodInfo getter = typeof(Find).GetProperty(nameof(Find.Maps)).GetMethod;
        MethodInfo visible = typeof(LastStandMapVisibility).GetMethod(nameof(VisibleMaps), BindingFlags.Static | BindingFlags.NonPublic);
        return HarmonyHelper.ReplaceMethodCall(instructions, getter, visible, "未找到殖民者栏使用的地图列表。");
    }

    private static List<Map> VisibleMaps()
    {
        List<Map> maps = Find.Maps;
        if (!LastStandEnvironment.HasActiveBackground)
            return maps;

        List<Map> visible = null;
        for (int i = 0; i < maps.Count; i++)
        {
            Map map = maps[i];
            if (Hidden(map))
            {
                if (visible == null)
                {
                    visible = new List<Map>(maps.Count - 1);
                    for (int j = 0; j < i; j++)
                        visible.Add(maps[j]);
                }
            }
            else
            {
                visible?.Add(map);
            }
        }
        return visible ?? maps;
    }
}
