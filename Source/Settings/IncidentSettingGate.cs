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
        Type harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
        Type methodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
        object harmony = Activator.CreateInstance(harmonyType, "xyzf.gd5.moreevents.incidentsettings");
        MethodInfo patch = harmonyType.GetMethod("Patch", [typeof(MethodBase), methodType, methodType, methodType, methodType]);
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        Type gate = typeof(IncidentSettingGate);
        object prefix = Activator.CreateInstance(methodType, gate.GetMethod(nameof(AllowIncident), callbacks));
        object postfix = Activator.CreateInstance(methodType, gate.GetMethod(nameof(RecordExecution), callbacks));

        // 叙事者会先查触发资格，剧本可以直接执行事件，两条入口都要读取当前设置。
        Type worker = typeof(IncidentWorker);
        MethodInfo canFire = worker.GetMethod(nameof(IncidentWorker.CanFireNow), [typeof(IncidentParms)]);
        MethodInfo execute = worker.GetMethod(nameof(IncidentWorker.TryExecute), [typeof(IncidentParms)]);
        patch.Invoke(harmony, [canFire, prefix, null, null, null]);
        patch.Invoke(harmony, [execute, prefix, postfix, null, null]);
    }

    private static bool AllowIncident(IncidentWorker __instance, IncidentParms parms, MethodBase __originalMethod, ref bool __result)
    {
        IncidentDef incident = __instance.def;
        if (!MoreEventsMod.OwnsIncident(incident) || IsDebug(parms))
            return true;

        // 原版资格检查只为非强制事件核对冷却，强制资格与所有执行入口在此补查。
        bool checkCooldown = parms.forced || __originalMethod.Name == nameof(IncidentWorker.TryExecute);
        string eventId = incident.defName;
        if (parms.target != null && (parms.forced || MoreEventsMod.IsEventEnabled(eventId))
            && MoreEventsMod.MeetsEarliestDay(eventId)
            && MoreEventsMod.MeetsWealthThreshold(eventId, parms.target as Map)
            && (!checkCooldown || !__instance.FiredTooRecently(parms.target)))
            return true;

        __result = false;
        return false;
    }

    private static void RecordExecution(IncidentWorker __instance, IncidentParms parms, bool __runOriginal, bool __result)
    {
        IncidentDef incident = __instance.def;
        if (!__runOriginal || !__result || !MoreEventsMod.OwnsIncident(incident) || IsDebug(parms))
            return;

        // 剧本直接执行与强制事件可能绕过原版写入，统一补记到同一份存档记录。
        parms.target.StoryState.lastFireTicks[incident] = GenTicks.TicksGame;
    }

    private static bool IsDebug(IncidentParms parms) => Prefs.DevMode && parms is DebugIncidentParms;
}

// 项目专用开发参数只用于立即执行，普通强制事件仍需检查天数、财富及冷却。
internal sealed class DebugIncidentParms : IncidentParms
{
    internal string FailureReason;

    internal DebugIncidentParms() => forced = true;
}
