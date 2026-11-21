using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandCaravanGuard
{
    static LastStandCaravanGuard()
    {
        // 原版重组组件的判定属性不可覆写，沿用项目的运行时 Harmony 注册方式。
        RegisterPrefix(typeof(FormCaravanComp).GetProperty(nameof(FormCaravanComp.AnyActiveThreatNow)).GetMethod,
            nameof(BeforeReformThreatCheck));
        RegisterPrefix(typeof(Dialog_FormCaravan).GetMethod("TryReformCaravan", BindingFlags.Instance | BindingFlags.NonPublic),
            nameof(BeforeReformCaravan));

        void RegisterPrefix(MethodInfo original, string callback)
        {
            MethodInfo method = typeof(LastStandCaravanGuard).GetMethod(callback, BindingFlags.Static | BindingFlags.NonPublic);
            LastStandPatches.Register(original, prefix: method);
        }
    }

    private static bool BeforeReformThreatCheck(FormCaravanComp __instance, ref bool __result)
    {
        if (__instance.parent is not LastStandSite { BlocksCaravanReform: true })
            return true;

        // 仅阻止重组组件进入安全状态，真实敌对目标的判断仍由原版处理。
        __result = true;
        return false;
    }

    private static bool BeforeReformCaravan(Map ___map, ref bool __result)
    {
        if (___map.Parent is not LastStandSite { BlocksCaravanReform: true } site)
            return true;

        // 对话框确认时复查，防止已经打开的重组窗口绕过判定。
        Messages.Message("MessagePlayerTriedToLeaveMapViaExitGrid_CantReform".Translate(), site,
            MessageTypeDefOf.RejectInput, historical: false);
        __result = false;
        return false;
    }
}
