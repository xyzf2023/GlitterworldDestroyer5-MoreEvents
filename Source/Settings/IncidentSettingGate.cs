using System;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME;

[StaticConstructorOnStartup]
internal static class IncidentSettingGate
{
    static IncidentSettingGate()
    {
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        Type gate = typeof(IncidentSettingGate);
        MethodInfo canFirePrefix = gate.GetMethod(nameof(AllowCanFire), callbacks);
        MethodInfo executePrefix = gate.GetMethod(nameof(AllowExecute), callbacks);
        MethodInfo postfix = gate.GetMethod(nameof(RecordExecution), callbacks);

        // 叙事者会先查触发资格，剧本可以直接执行事件，两条入口都要读取当前设置。
        Type worker = typeof(IncidentWorker);
        MethodInfo canFire = worker.GetMethod(nameof(IncidentWorker.CanFireNow), [typeof(IncidentParms)]);
        MethodInfo execute = worker.GetMethod(nameof(IncidentWorker.TryExecute), [typeof(IncidentParms)]);
        HarmonyHelper.Patch(canFire, prefix: canFirePrefix);
        HarmonyHelper.Patch(execute, prefix: executePrefix, postfix: postfix);
    }

    private static bool AllowCanFire(IncidentWorker __instance, IncidentParms parms, ref bool __result)
    {
        return CheckAllowed(__instance, parms, checkCooldown: parms.forced, ref __result);
    }

    private static bool AllowExecute(IncidentWorker __instance, IncidentParms parms, ref bool __result)
    {
        return CheckAllowed(__instance, parms, checkCooldown: true, ref __result);
    }

    private static bool CheckAllowed(IncidentWorker worker, IncidentParms parms, bool checkCooldown, ref bool result)
    {
        IncidentDef incident = worker.def;
        if (!MoreEventsMod.OwnsIncident(incident) || IsDebug(parms))
            return true;

        // 原版资格检查只为非强制事件核对冷却，强制资格与所有执行入口在此补查。
        string eventId = incident.defName;
        if (parms.target != null && (parms.forced || MoreEventsMod.IsEventEnabled(eventId))
            && MoreEventsMod.MeetsEarliestDay(eventId)
            && MoreEventsMod.MeetsWealthThreshold(eventId, parms.target as Map)
            && (!checkCooldown || !worker.FiredTooRecently(parms.target)))
        {
            return true;
        }

        result = false;
        return false;
    }

    private static void RecordExecution(IncidentWorker __instance, IncidentParms parms, bool __runOriginal, bool __result)
    {
        IncidentDef incident = __instance.def;
        if (!__runOriginal || !__result || !MoreEventsMod.OwnsIncident(incident) || IsDebug(parms))
            return;

        // 剧本直接执行与强制事件可能绕过原版写入，统一补记到同一份存档记录。
        if (parms.target?.StoryState is { } storyState)
            storyState.lastFireTicks[incident] = GenTicks.TicksGame;
    }

    private static bool IsDebug(IncidentParms parms) => Prefs.DevMode && parms is DebugIncidentParms;
}

// 项目专用开发参数只用于立即执行，普通强制事件仍需检查天数、财富及冷却。
internal sealed class DebugIncidentParms : IncidentParms
{
    internal string FailureReason;

    internal DebugIncidentParms() => forced = true;
}
