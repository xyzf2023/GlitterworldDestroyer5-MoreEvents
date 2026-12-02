using System;
using System.Runtime.CompilerServices;
using Verse;

namespace xyzf.GD5ME;

// 沿用原版静态构造顺序，同时标记需要纳入成功汇总的补丁入口。
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class HarmonyPatchOnStartupAttribute : StaticConstructorOnStartup
{
}

[StaticConstructorOnStartup]
internal static class HarmonyPatchInitialization
{
    private static volatile bool patchFailed;

    static HarmonyPatchInitialization()
    {
        // 单独排在加载事件之后，使该事件内的静态构造和延迟重建补丁的回调全部先结束。
        LongEventHandler.QueueLongEvent(ReportSuccess, null, doAsynchronously: false,
            exceptionHandler: null, forceHideUI: true);
    }

    internal static void WarnPatchFailed(string message)
    {
        patchFailed = true;
        Log.Warning(message);
    }

    private static void ReportSuccess()
    {
        // 原版已逐个运行构造器并记录异常；CLR 会保留失败结果，成功的构造器不会重复执行。
        foreach (Type type in typeof(HarmonyPatchInitialization).Assembly.DefinedTypes)
        {
            if (!type.IsDefined(typeof(HarmonyPatchOnStartupAttribute), inherit: false))
                continue;
            try
            {
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            }
            catch (TypeInitializationException)
            {
                return;
            }
        }
        if (!patchFailed)
            Log.Message("[GD5ME]Harmony补丁初始化成功。");
    }
}
