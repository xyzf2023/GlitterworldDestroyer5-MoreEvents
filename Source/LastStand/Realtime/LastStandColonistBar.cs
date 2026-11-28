using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandColonistBar
{
    static LastStandColonistBar()
    {
        HarmonyHelper.Patch(typeof(ColonistBar).GetMethod("CheckRecacheEntries", BindingFlags.NonPublic | BindingFlags.Instance),
            transpiler: typeof(LastStandColonistBar).GetMethod(nameof(CreateColonistBarTranspiler), BindingFlags.Static | BindingFlags.NonPublic));
    }

    // Harmony 保存工厂方法，每次重建补丁时由工厂绑定实际的指令类型。
    private static MethodInfo CreateColonistBarTranspiler(MethodBase original)
    {
        MethodInfo transpiler = typeof(LastStandColonistBar).GetMethod(nameof(FilterColonistBarInput),
            BindingFlags.Static | BindingFlags.NonPublic);
        return transpiler.MakeGenericMethod(HarmonyHelper.InstructionType);
    }

    // 原版会为零殖民者的地图也创建可点击的空头像。仅替换殖民者栏的输入，保留地图的原版 Tick 和存档。
    private static IEnumerable<T> FilterColonistBarInput<T>(IEnumerable<T> instructions)
    {
        MethodInfo getter = typeof(Find).GetProperty(nameof(Find.Maps)).GetMethod;
        MethodInfo visible = typeof(LastStandColonistBar).GetMethod(nameof(VisibleMaps), BindingFlags.Static | BindingFlags.NonPublic);
        var trace = new LastStandColonistBarPatchTrace(typeof(T), getter);
        foreach (T instruction in HarmonyHelper.ReplaceMethodCall(instructions, getter, visible,
                     "未找到殖民者栏使用的地图列表。", onCompared: trace.Observe, onCompleted: trace.Report))
            yield return instruction;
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
            if (LastStandEnvironment.IsBackgroundMap(map))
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
