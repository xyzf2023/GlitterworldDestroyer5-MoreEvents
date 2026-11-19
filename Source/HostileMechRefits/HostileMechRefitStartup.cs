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

        // 机械体尸体沿用生前的种族数据，配装组件只挂到 Pawn 类别的定义上。
        var properties = new CompProperties(typeof(CompHostileMechRefit));
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (def.category == ThingCategory.Pawn && def.race?.IsMechanoid == true)
                def.comps.Add(properties);
        }

        // 通过已加载的 Harmony 注册本体设置界面的回调，项目无需额外的程序集引用。
        Type harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
        Type methodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
        MethodInfo drawSettings = typeof(GDSettings).GetMethod(nameof(GDSettings.DoWindowContents));
        MethodInfo syncSettings = typeof(MoreEventsMod).GetMethod(nameof(MoreEventsMod.SyncHostileMechRefitsWithBase),
            BindingFlags.Static | BindingFlags.NonPublic);
        object harmony = Activator.CreateInstance(harmonyType, "xyzf.gd5.moreevents");
        object postfix = Activator.CreateInstance(methodType, syncSettings);
        MethodInfo patch = harmonyType.GetMethod("Patch", [typeof(MethodBase), methodType, methodType, methodType, methodType]);
        patch.Invoke(harmony, [drawSettings, null, postfix, null, null]);
        MoreEventsMod.SyncHostileMechRefitsWithBase();
    }
}
