using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingGroups;

internal static class PassingGroupTravel
{
    internal static LordJob_PassingGroup GetTransit(Pawn pawn) =>
        LordJob_PassingGroup.HasActiveTransit && pawn.GetLord()?.LordJob is LordJob_PassingGroup { IsTransiting: true } job
            ? job : null;

    internal static bool IsTravelEnemy(Pawn pawn, Thing target) =>
        target is Pawn { Spawned: true, Dead: false } enemy && enemy.Map == pawn.Map &&
        enemy.Faction?.IsPlayer != true && !enemy.IsPlayerControlled && pawn.HostileTo(enemy);

    internal static void RegisterPatches(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        patch(typeof(ThinkNode_ConditionalCanDoConstantThinkTreeJobNow).GetMethod("Satisfied", privateInstance),
            null, Callback(nameof(AfterConstantThinkCheck)));
        patch(typeof(Pawn_PathFollower).GetMethod("MakeBashBlockerJob", privateInstance),
            Callback(nameof(BeforeBashBlocker)), null);
        patch(typeof(Pawn).GetProperty(nameof(Pawn.CanAttackWhenPathingBlocked)).GetMethod,
            null, Callback(nameof(AfterCanAttackBlocker)));
        patch(typeof(JobDriver_Wait).GetMethod("CheckForAutoAttack", privateInstance),
            Callback(nameof(BeforeWaitAutoAttack)), null);
    }

    private static MethodInfo Callback(string name) =>
        typeof(PassingGroupTravel).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

    private static void AfterConstantThinkCheck(Pawn pawn, ref bool __result)
    {
        // 常驻决策树优先于 Lord 职责，过境期间暂停其中的拆建或闲逛等工作。
        if (__result && LordJob_PassingGroup.HasActiveTransit && pawn.Spawned && GetTransit(pawn) != null)
            __result = false;
    }

    private static bool BeforeBashBlocker(Pawn ___pawn)
    {
        if (!LordJob_PassingGroup.HasActiveTransit || GetTransit(___pawn) is not { } transit)
            return true;

        // 丢弃撞上建筑的旧路径，重新寻路后再判断指定出口是否可达。
        ___pawn.pather.StopDead();
        if (___pawn.jobs.curDriver is JobDriver_PassingGroupWalk walk &&
            (transit.TryGetWaypoint(___pawn, out _) || transit.MaxExitPathFailures > 1))
            walk.Notify_PatherFailed();
        else
            ___pawn.jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
        return false;
    }

    private static void AfterCanAttackBlocker(Pawn __instance, ref bool __result)
    {
        if (!__result || !LordJob_PassingGroup.HasActiveTransit || GetTransit(__instance) is not { } transit)
            return;

        // 禁止对玩家发起自动近战。原版会结束当前工作并再次寻路。
        Pawn blocker = PawnUtility.PawnBlockingPathAt(__instance.pather.nextCell, __instance);
        __result = transit.CanMarch && IsTravelEnemy(__instance, blocker);
    }

    private static bool BeforeWaitAutoAttack(JobDriver_Wait __instance) =>
        !LordJob_PassingGroup.HasActiveTransit || GetTransit(__instance.pawn) == null;
}

public sealed class JobGiver_PassingGroupTravel : JobGiver_AIDefendSelf
{
    protected override bool ShouldLoseTarget(Pawn pawn) =>
        !PassingGroupTravel.IsTravelEnemy(pawn, pawn.mindState.enemyTarget) || base.ShouldLoseTarget(pawn);

    protected override Job TryGiveJob(Pawn pawn)
    {
        LordJob_PassingGroup transit = PassingGroupTravel.GetTransit(pawn);
        if (transit == null || pawn.Downed)
            return null;

        Job combat = transit.CanMarch && pawn.Position != transit.ExitCell ? base.TryGiveJob(pawn) : null;
        if (combat != null)
        {
            if (combat.def != JobDefOf.Wait_Combat)
                return combat;

            // 原版警戒会重新自动索敌；过境时只射击撤退 AI 已选中的目标。
            Job shot = JobMaker.MakeJob(JobDefOf.AttackStatic, pawn.mindState.enemyTarget);
            shot.maxNumStaticAttacks = 1;
            shot.expiryInterval = combat.expiryInterval;
            shot.checkOverrideOnExpire = true;
            shot.endIfCantShootTargetFromCurPos = true;
            JobMaker.ReturnToPool(combat);
            return shot;
        }

        pawn.mindState.enemyTarget = null;
        Job walk = JobMaker.MakeJob(PassingGroupTravelDefOf.GD5ME_PassingGroupWalk, transit.ExitCell);
        walk.locomotionUrgency = LocomotionUrgency.Walk;
        return walk;
    }
}

public sealed class JobDriver_PassingGroupWalk : JobDriver
{
    private const int WaypointBlockedTicks = 180;
    private const int MovingExitCheckInterval = 60;
    private IntVec3 lastExitFailureCell = IntVec3.Invalid;
    private int exitPathFailures;
    private int lastExitCheckTick = -MovingExitCheckInterval;

    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    public override void Notify_PatherFailed()
    {
        if (PassingGroupTravel.GetTransit(pawn) is not { CanMarch: true } transit)
            return;
        lastExitCheckTick = Find.TickManager.TicksGame;
        if (!transit.CanReachExit(pawn))
        {
            transit.NotifyPathBlocked();
            return;
        }

        if (transit.TryGetWaypoint(pawn, out IntVec3 waypoint))
        {
            transit.AdvanceWaypoint(pawn, waypoint);
            return;
        }

        if (lastExitFailureCell != pawn.Position)
            exitPathFailures = 0;
        lastExitFailureCell = pawn.Position;
        if (++exitPathFailures >= transit.MaxExitPathFailures)
            transit.NotifyPathBlocked();
    }

    public override void Notify_PatherArrived()
    {
        if (PassingGroupTravel.GetTransit(pawn) is not { CanMarch: true } transit)
            return;
        if (transit.TryGetWaypoint(pawn, out IntVec3 waypoint))
        {
            transit.AdvanceWaypoint(pawn, waypoint);
            UpdateDestination();
        }
        else
            transit.LeaveThroughExit(pawn);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        Toil walk = ToilMaker.MakeToil();
        walk.defaultCompleteMode = ToilCompleteMode.Never;
        walk.initAction = UpdateDestination;
        walk.AddPreTickIntervalAction(delta =>
        {
            if (pawn.IsHashIntervalTick(120, delta) && PassingGroupTravel.GetTransit(pawn) is { CanMarch: true })
                pawn.jobs.CheckForJobOverride();
        });
        walk.tickIntervalAction = delta =>
        {
            if (pawn.IsHashIntervalTick(15, delta))
                UpdateDestination();
        };
        walk.AddFinishAction(() => pawn.pather.StopDead());
        yield return walk;
    }

    private void UpdateDestination()
    {
        if (PassingGroupTravel.GetTransit(pawn) is not { CanMarch: true } transit || pawn.Downed)
            return;

        int now = Find.TickManager.TicksGame;
        // 正常步行未受阻时每 60 刻检查一次出口可达性；停止、将碰撞或寻路失败时立即检查。
        bool needExitCheck = !pawn.pather.Moving || pawn.pather.WillCollideNextCell
            || now - lastExitCheckTick >= MovingExitCheckInterval;
        if (needExitCheck)
        {
            lastExitCheckTick = now;
            if (!transit.CanReachExit(pawn))
            {
                transit.NotifyPathBlocked();
                pawn.pather.StopDead();
                return;
            }
        }

        // 经过内侧途经点旁即可继续，各成员只需在地图出口走到指定格。
        while (transit.TryGetWaypoint(pawn, out IntVec3 waypoint))
        {
            if (pawn.pather.Moving && pawn.pather.Destination.Cell == waypoint)
            {
                // 途经点前长期被其他单位堵住时，只有当前成员绕过这一站。
                if (!pawn.pather.WillCollideNextCell || now - pawn.pather.LastMovedTick < WaypointBlockedTicks)
                    return;
            }
            else if (waypoint.Standable(pawn.Map) && !pawn.CanReachImmediate(waypoint, PathEndMode.Touch) &&
                pawn.CanReach(waypoint, PathEndMode.Touch, Danger.Deadly))
            {
                pawn.pather.StartPath(waypoint, PathEndMode.Touch);
                return;
            }
            transit.AdvanceWaypoint(pawn, waypoint);
        }
        if (pawn.Position == transit.ExitCell)
            transit.LeaveThroughExit(pawn);
        else if (!pawn.pather.Moving || pawn.pather.Destination.Cell != transit.ExitCell)
            pawn.pather.StartPath(transit.ExitCell, PathEndMode.OnCell);
    }
}

[DefOf]
public static class PassingGroupTravelDefOf
{
    public static DutyDef GD5ME_PassingGroupTransit;

    public static JobDef GD5ME_PassingGroupWalk;

    static PassingGroupTravelDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(PassingGroupTravelDefOf));
}
