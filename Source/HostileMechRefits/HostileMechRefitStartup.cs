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
        HarmonyHelper.Patch(drawSettings, postfix: syncSettings);
        MoreEventsMod.SyncHostileMechRefitsWithBase();
    }
}
