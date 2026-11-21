using System;
using System.Reflection;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

[StaticConstructorOnStartup]
internal static class ChameleonRaidPatches
{
    private readonly record struct DamageState(Hediff_ChameleonDisguise Disguise, Map Map, IntVec3 Cell);

    static ChameleonRaidPatches()
    {
        if (!ModsConfig.IsActive(ChameleonRaidDefOf.FusionPackageId))
            return;

        // 沿用项目的注册方式，读取游戏已加载的 Harmony。
        Type harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
        Type methodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
        object harmony = Activator.CreateInstance(harmonyType, "xyzf.gd5.moreevents.chameleonraid");
        MethodInfo applyPatch = harmonyType.GetMethod("Patch", [typeof(MethodBase), methodType, methodType, methodType, methodType]);

        void Register(MethodBase original, MethodInfo prefix, MethodInfo postfix)
        {
            object Wrap(MethodInfo method) => method == null ? null : Activator.CreateInstance(methodType, method);
            applyPatch.Invoke(harmony, [original, Wrap(prefix), Wrap(postfix), null, null]);
        }

        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        Register(typeof(Thing).GetMethod(nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
            typeof(ChameleonRaidPatches).GetMethod(nameof(BeforeDamage), callbacks),
            typeof(ChameleonRaidPatches).GetMethod(nameof(AfterDamage), callbacks));
        IncidentWorker_ChameleonRaid.Register(Register);
        ChameleonDisguiseInspection.Register(Register);
        ChameleonDisguiseVisuals.Register(Register);
        ChameleonDisguiseWeaponUI.Register(Register);
        ChameleonDisguiseWeaponVisuals.Register(Register);
    }

    private static void BeforeDamage(Thing __instance, out DamageState __state)
    {
        // 伤害结算中就可能生成甚至销毁尸体，提前保留受击地点与这次伪装。
        __state = default;
        if (__instance is Pawn { Dead: false } pawn && Hediff_ChameleonDisguise.For(pawn) is { } disguise
            && pawn.MapHeld is Map map)
            __state = new DamageState(disguise, map, pawn.PositionHeld);
    }

    private static void AfterDamage(DamageWorker.DamageResult __result, DamageState __state)
    {
        if (__state.Disguise != null && (__result is { totalDamageDealt: > 0f } || __state.Disguise.pawn.Dead))
            __state.Disguise.Reveal(__state.Map, __state.Cell);
    }
}
