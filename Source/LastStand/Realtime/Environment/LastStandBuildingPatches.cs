using System;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandBuildingPatches
{
    internal static void Register()
    {
        LastStandEnvironment.Patch<PowerNetManager>(nameof(PowerNetManager.PowerNetsTick));
        LastStandEnvironment.Patch<PowerNetManager>(nameof(PowerNetManager.UpdatePowerNetsAndConnections_First));
        Add<CompPowerTrader>("get_PowerOn", nameof(BeforeBuildingActivation));
        // 直射、抛物线射弹和轰炸均判断护盾是否激活，机体自身的护盾照常工作。
        Add<CompProjectileInterceptor>("get_Active", nameof(BeforeBuildingActivation));
        Add<CompProjectileInterceptor>(nameof(CompProjectileInterceptor.PostPreApplyDamage), nameof(BeforeShieldDamage));
        Add<Building_Trap>(nameof(Building_Trap.Spring), nameof(BeforeTrapSpring));
        Add<CompExplosive>(nameof(CompExplosive.StartWick), nameof(BeforeBuildingWick));
        Add<CompExplosive>("Detonate", nameof(BeforeBuildingDetonate));

        // 静态门按实际开闭状态参与寻路，避免工作已暂停的门仍被当作可打开。
        Add<Building_Door>(nameof(Building_Door.PawnCanOpen), nameof(BeforeDoorCanOpen));
        Add<Building_JammedDoor>(nameof(Building_Door.PawnCanOpen), nameof(BeforeDoorCanOpen));
        Add<Building_Door>("get_FreePassage", nameof(BeforeDoorFreePassage));
        Add<Building_Door>("DoorOpen", nameof(BeforeDoorOpen));
        Add<Building_Door>("DoorTryClose", nameof(BeforeDoorCanOpen));

        Add<Thing>(nameof(Thing.TakeDamage), nameof(BeforeWallDamage));
        Add<Thing>(nameof(Thing.Kill), nameof(CanDamageWall));
        Add<Mineable>(nameof(Mineable.Kill), nameof(CanDamageWall));
        Add<JobDriver_Mine>("DoDamage", nameof(BeforeMiningDamage));
        Add<Mineable>(nameof(Mineable.DestroyMined), nameof(CanDamageWall));
        Add<Building>(nameof(Building.Destroy), nameof(CanDestroyWall));
        Add<Mineable>(nameof(Mineable.Destroy), nameof(CanDestroyWall));
    }

    private static void Add<T>(string target, string prefix)
    {
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        Type owner = typeof(LastStandBuildingPatches);
        HarmonyHelper.Patch(typeof(T).GetMethod(target, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
            owner.GetMethod(prefix, callbacks));
    }

    private static bool IsInactiveBuilding(Thing thing)
        => thing.def.category == ThingCategory.Building && LastStandEnvironment.GetBackgroundSite(thing.Map) != null;

    private static bool BeforeBuildingActivation(ThingComp __instance, ref bool __result)
    {
        if (!IsInactiveBuilding(__instance.parent))
            return true;
        __result = false;
        return false;
    }

    private static bool BeforeShieldDamage(CompProjectileInterceptor __instance, ref bool absorbed)
    {
        if (!IsInactiveBuilding(__instance.parent))
            return true;
        absorbed = false;
        return false;
    }

    private static bool BeforeTrapSpring(Building_Trap __instance) => !IsInactiveBuilding(__instance);

    private static bool BeforeBuildingWick(CompExplosive __instance) => !IsInactiveBuilding(__instance.parent);

    private static bool BeforeBuildingDetonate(CompExplosive __instance, Map map)
        => __instance.parent.def.category != ThingCategory.Building || LastStandEnvironment.GetBackgroundSite(map) == null;

    private static bool BeforeDoorCanOpen(Building_Door __instance, ref bool __result)
    {
        if (!IsInactiveBuilding(__instance))
            return true;
        __result = false;
        return false;
    }

    private static bool BeforeDoorOpen(Building_Door __instance) => !IsInactiveBuilding(__instance);

    private static bool BeforeDoorFreePassage(Building_Door __instance, ref bool __result)
    {
        if (!IsInactiveBuilding(__instance))
            return true;
        __result = __instance.Open;
        return false;
    }

    private static bool BeforeWallDamage(Thing __instance, ref DamageWorker.DamageResult __result)
    {
        if (CanDamageWall(__instance))
            return true;
        __result = new DamageWorker.DamageResult();
        return false;
    }

    private static bool BeforeMiningDamage(Thing target) => CanDamageWall(target);

    // 仅拦截战斗破坏与拆除，放行程序化抹除与替换，避免破坏 Destroy 契约。
    private static bool CanDestroyWall(Thing __instance, DestroyMode mode) =>
        mode is DestroyMode.Vanish or DestroyMode.WillReplace || CanDamageWall(__instance);

    // 原版建图先完成清障；后台交战和撤离均保留墙体，玩家到场后恢复原版处理。
    private static bool CanDamageWall(Thing __instance) => !LastStandEnvironment.IsWall(__instance) ||
        __instance.Map == MapGenerator.mapBeingGenerated || LastStandEnvironment.GetBackgroundSite(__instance.Map) == null;
}
