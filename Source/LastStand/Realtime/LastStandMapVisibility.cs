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
        LastStandPatches.Register(typeof(ColonistBar).GetMethod("CheckRecacheEntries", BindingFlags.NonPublic | BindingFlags.Instance),
            transpiler: Callback(nameof(CreateColonistBarTranspiler)));
        LastStandPatches.Register(typeof(Game).GetProperty(nameof(Game.CurrentMap)).SetMethod, Callback(nameof(CanSelectMap)));
        LastStandPatches.Register(typeof(Storyteller).GetProperty(nameof(Storyteller.AllIncidentTargets)).GetMethod,
            postfix: Callback(nameof(FilterIncidentTargets)));
        LastStandPatches.Register(typeof(LetterStack).GetMethod(nameof(LetterStack.ReceiveLetter),
            [typeof(Letter), typeof(string), typeof(int), typeof(bool)]), Callback(nameof(CanShowLetter)));
        LastStandPatches.Register(typeof(Messages).GetMethod(nameof(Messages.Message), [typeof(Message), typeof(bool)]),
            Callback(nameof(CanShowMessage)));
    }

    private static bool Hidden(Map map) => map?.Parent is LastStandSite { BackgroundActive: true };
    private static bool CanSelectMap(Map value) => !Hidden(value) || LastStandPlayerArrival.IsGravshipLandingMap(value);

    private static void FilterIncidentTargets(List<IIncidentTarget> __result) =>
        __result.RemoveAll(static target => target is Map map && Hidden(map));

    // 地点信件仍然可见；只隐藏能让玩家看到未到访地图内部的战斗通知。
    private static bool CanShowLetter(Letter let) => !OnlyHiddenCells(let.lookTargets);
    private static bool CanShowMessage(Message msg) => !OnlyHiddenCells(msg.lookTargets);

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
        return transpiler.MakeGenericMethod(LastStandPatches.InstructionType);
    }

    // 原版会为零殖民者的地图也创建可点击的空头像。仅替换殖民者栏的输入，保留地图的原版 Tick 和存档。
    private static IEnumerable<T> FilterColonistBarInput<T>(IEnumerable<T> instructions)
    {
        FieldInfo operand = typeof(T).GetField("operand");
        MethodInfo getter = typeof(Find).GetProperty(nameof(Find.Maps)).GetMethod;
        MethodInfo visible = typeof(LastStandMapVisibility).GetMethod(nameof(VisibleMaps), BindingFlags.Static | BindingFlags.NonPublic);
        bool replaced = false;
        foreach (T instruction in instructions)
        {
            if (Equals(operand.GetValue(instruction), getter))
            {
                operand.SetValue(instruction, visible);
                replaced = true;
            }
            yield return instruction;
        }
        if (!replaced)
            throw new InvalidOperationException("未找到殖民者栏使用的地图列表。");
    }

    private static List<Map> VisibleMaps()
    {
        List<Map> maps = Find.Maps;
        return maps.Exists(Hidden) ? maps.FindAll(static map => !Hidden(map)) : maps;
    }
}
