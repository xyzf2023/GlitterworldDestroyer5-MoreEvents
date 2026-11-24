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

        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        HarmonyHelper.Patch(typeof(Thing).GetMethod(nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
            typeof(ChameleonRaidPatches).GetMethod(nameof(BeforeDamage), callbacks),
            typeof(ChameleonRaidPatches).GetMethod(nameof(AfterDamage), callbacks));
        HarmonyHelper.Patch(typeof(Pawn).GetMethod(nameof(Pawn.Kill), [typeof(DamageInfo?), typeof(Hediff)]),
            typeof(ChameleonRaidPatches).GetMethod(nameof(BeforeKill), callbacks),
            typeof(ChameleonRaidPatches).GetMethod(nameof(AfterKill), callbacks));
        HarmonyHelper.Patch(typeof(HediffSet).GetMethod(nameof(HediffSet.Clear)),
            postfix: typeof(ChameleonRaidPatches).GetMethod(nameof(AfterHediffSetClear), callbacks));
        HarmonyHelper.Patch(typeof(Pawn).GetMethod(nameof(Pawn.Discard), [typeof(bool)]),
            postfix: typeof(ChameleonRaidPatches).GetMethod(nameof(AfterPawnDiscard), callbacks));
        IncidentWorker_ChameleonRaidBase.Register(HarmonyHelper.Patch);
        ChameleonDisguiseInspection.Register(HarmonyHelper.Patch);
        ChameleonDisguiseVisuals.Register(HarmonyHelper.Patch);
        ChameleonDisguiseWeaponUI.Register(HarmonyHelper.Patch);
        ChameleonDisguiseWeaponVisuals.Register(HarmonyHelper.Patch);
    }

    private static void AfterHediffSetClear(HediffSet __instance)
    {
        if (Hediff_ChameleonDisguise.HasAnyActive)
            Hediff_ChameleonDisguise.NotifyHediffSetCleared(__instance.pawn);
    }

    private static void AfterPawnDiscard(Pawn __instance)
    {
        if (Hediff_ChameleonDisguise.HasAnyActive || Hediff_ChameleonDisguise.HasAnyRaidMembers)
            Hediff_ChameleonDisguise.NotifyPawnDiscarded(__instance);
    }

    private static void BeforeDamage(Thing __instance, out DamageState __state)
    {
        // 伤害结算中就可能生成甚至销毁尸体，提前保留受击地点与这次伪装。
        __state = default;
        if (!Hediff_ChameleonDisguise.HasAnyActive)
            return;

        if (__instance is Pawn { Dead: false } pawn && Hediff_ChameleonDisguise.For(pawn) is { } disguise)
        {
            Map map = pawn.MapHeld;
            if (map == null && !disguise.IsRaidDisguise)
                return;

            __state = new DamageState(disguise, map, pawn.PositionHeld);
        }
    }

    private static void AfterDamage(DamageWorker.DamageResult __result, DamageState __state)
    {
        if (__state.Disguise is { } disguise
            && (__result is { totalDamageDealt: > 0f } || (!disguise.IsRaidDisguise && disguise.pawn.Dead)))
            disguise.Reveal(__state.Map, __state.Cell);
    }

    private static void BeforeKill(Pawn __instance, out DamageState __state)
    {
        __state = Hediff_ChameleonDisguise.HasAnyActive && !__instance.Dead
            && Hediff_ChameleonDisguise.For(__instance) is { IsRaidDisguise: true } disguise
            ? new DamageState(disguise, __instance.MapHeld, __instance.PositionHeld) : default;
    }

    private static void AfterKill(Pawn __instance, DamageState __state)
    {
        if (!__instance.Dead)
            return;

        if (Hediff_ChameleonDisguise.HasAnyRaidMembers)
            Hediff_ChameleonDisguise.RevealRaidMembers(__instance);
        __state.Disguise?.Reveal(__state.Map, __state.Cell);
    }
}
