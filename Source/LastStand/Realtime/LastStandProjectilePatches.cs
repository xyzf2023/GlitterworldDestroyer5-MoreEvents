using System.Reflection;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandProjectilePatches
{
    static LastStandProjectilePatches()
    {
        HarmonyHelper.Patch(typeof(Projectile).GetMethod("CheckForFreeIntercept",
                BindingFlags.Instance | BindingFlags.NonPublic, [typeof(IntVec3)]),
            typeof(LastStandProjectilePatches).GetMethod(nameof(BeforeCellIntercept),
                BindingFlags.Static | BindingFlags.NonPublic));
    }

    private static bool BeforeCellIntercept(Projectile __instance, IntVec3 c, ref bool __result)
    {
        if (!LastStandEnvironment.HasRealtimeBattlefield)
            return true;

        Map map = __instance.Map;
        if (map == null || c.InBounds(map) || map.Parent is not LastStandSite { RealtimeBattlefield: true })
            return true;

        // 原版分段采样可能越过地图边缘。跳过该格的拦截检查，弹丸出界仍由原版更新处理。
        __result = false;
        return false;
    }
}
