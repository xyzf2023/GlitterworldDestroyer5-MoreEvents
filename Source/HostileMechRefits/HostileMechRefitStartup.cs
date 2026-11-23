using System;
using System.Reflection;
using GD3;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

[StaticConstructorOnStartup]
internal static class HostileMechRefitStartup
{
    static HostileMechRefitStartup()
    {
        if (!MoreEventsMod.HostileMechRefitsAvailable)
            return;

        // 机械族尸体沿用生前的种族数据，配装组件只挂到 Pawn 类别的定义上。
        var properties = new CompProperties(typeof(CompHostileMechRefit));
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (def.category == ThingCategory.Pawn && def.race?.IsMechanoid == true)
                def.comps.Add(properties);
        }

        MethodInfo drawSettings = typeof(GDSettings).GetMethod(nameof(GDSettings.DoWindowContents));
        MethodInfo syncSettings = typeof(MoreEventsMod).GetMethod(nameof(MoreEventsMod.SyncHostileMechRefitsWithBase),
            BindingFlags.Static | BindingFlags.NonPublic);
        HostileRefitPatches.RegisterPostfix(drawSettings, syncSettings);
        MoreEventsMod.SyncHostileMechRefitsWithBase();
    }
}

internal static class HostileRefitPatches
{
    // 从已加载的 Harmony 注册回调，保留 XML 解析和 Def 初始化各自的时机。
    private static readonly Type HarmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
    private static readonly Type MethodType = HarmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
    private static readonly object Harmony = Activator.CreateInstance(HarmonyType, "xyzf.gd5.moreevents");
    private static readonly MethodInfo Patch = HarmonyType.GetMethod("Patch",
        [typeof(MethodBase), MethodType, MethodType, MethodType, MethodType]);

    internal static void RegisterPostfix(MethodInfo target, MethodInfo postfix) =>
        Patch.Invoke(Harmony, [target, null, Activator.CreateInstance(MethodType, postfix), null, null]);
}
