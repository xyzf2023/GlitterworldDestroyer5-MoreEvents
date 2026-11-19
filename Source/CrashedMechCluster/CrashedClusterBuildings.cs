using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

internal static class CrashedClusterBuildings
{
    internal static void Prepare(Building building)
    {
        if (building.Faction != null)
            building.SetFaction(null);

        building.GetComp<CompProjectileInterceptor>()?.Notify_LordDestroyed();

        if (building.GetComp<CompSpawnerPawn>() is { } assembler)
        {
            assembler.canSpawnPawns = false;
            assembler.pawnsLeftToSpawn = 0;
        }

        if (building.GetComp<CompPawnSpawnOnWakeup>() is { } capsuleOrBeacon)
            capsuleOrBeacon.points = 0;

        if (building.GetComp<CompSendSignalOnCountdown>() is { } countdown)
        {
            countdown.ticksLeft = 0;
            countdown.signalTag = string.Empty;
        }

        if (building.GetComp<CompSendSignalOnMotion>() is { } motion)
        {
            motion.Expire();
            motion.signalTag = string.Empty;
            // 过期后原版停止扣减，清零启用倒计时让面板显示已过期。
            MotionTicksUntilEnabled(motion) = 0;
        }

        if (building.GetComp<CompWakeUpDormant>() is { } wakeUp)
        {
            // 原版会存储已发送的状态，阻止受伤或附近建造时再次广播。
            WakeUpSignalSent(wakeUp) = true;
            wakeUp.wakeUpIfTargetClose = false;
        }

        if (building.GetComp<CompCanBeDormant>() is { } dormancy)
        {
            dormancy.wakeUpSignalTag = null;
            dormancy.wakeUpSignalTags = null;
            dormancy.wakeUpOnTick = int.MinValue;

            if (dormancy is CompMechanoid mechanoid)
            {
                // 原版 Deactivate 会访问 Pawn 的健康组件，建筑直接使用同一存档字段。
                dormancy.wokeUpTick = int.MinValue;
                MechanoidDeactivated(mechanoid) = true;
            }
        }
    }

    internal static void ApplyImpactDamage(Building building, float remainingHealthFraction)
    {
        int remainingHp = Mathf.Max(1, Mathf.RoundToInt(building.MaxHitPoints * remainingHealthFraction));
        if (building.def != CrashedClusterDefOf.UnstablePowerCell)
        {
            building.HitPoints = Mathf.Min(building.HitPoints, remainingHp);
            return;
        }

        int damage = building.HitPoints - remainingHp;
        if (damage <= 0)
            return;

        // 原版挤压伤害对建筑按一比一扣血，使电池在着地后自行判定是否点燃引信。
        building.TakeDamage(new DamageInfo(DamageDefOf.Crush, damage));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "sentSignal")]
    private static extern ref bool WakeUpSignalSent(CompWakeUpDormant comp);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "deactivated")]
    private static extern ref bool MechanoidDeactivated(CompMechanoid comp);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "ticksUntilEnabled")]
    private static extern ref int MotionTicksUntilEnabled(CompSendSignalOnMotion comp);
}
