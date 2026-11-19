using System.Collections.Generic;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.BlackMechShelter;

public sealed class JobGiver_BlackMechShelter : ThinkNode_JobGiver
{
    private const float MeleeResponseRange = 8f;

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (ShelterBehavior.GetJob(pawn) is not { } job)
            return null;

        if (job.Leaving)
        {
            if (!pawn.Map.CanEverExit || !RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 edge, canBash: false))
                return WaitJob();
            Job exit = WalkJob(edge);
            exit.exitMapOnArrival = true;
            return exit;
        }

        ShelterArea area = new(pawn.Map, job);
        if (area.Contains(pawn.Position))
            job.Arriving = false;

        if (job.CanFight)
        {
            Job attack = TryGetAttackJob(pawn);
            if (attack != null)
                return attack;
        }

        if (!area.Contains(pawn.Position))
        {
            IntVec3 cell = area.FindReturnCell(pawn);
            return cell.IsValid ? WalkJob(cell) : WaitJob();
        }

        if (!job.CanFight)
        {
            Thing threat = FindNearbyThreat(pawn);
            if (threat != null)
            {
                IntVec3 cell = area.FindRetreatCell(pawn, threat, MeleeResponseRange, onFoot: true);
                if (cell.IsValid)
                {
                    Job retreat = WalkJob(cell);
                    retreat.locomotionUrgency = LocomotionUrgency.Jog;
                    return retreat;
                }

                return WaitJob();
            }
        }

        pawn.mindState.nextMoveOrderIsWait = !pawn.mindState.nextMoveOrderIsWait;
        if (!pawn.mindState.nextMoveOrderIsWait)
        {
            IntVec3 wander = area.FindWanderCell(pawn);
            if (wander.IsValid)
                return WalkJob(wander);
        }

        return WaitJob();
    }

    internal static Job WaitJob() => JobMaker.MakeJob(ShelterBehaviorDefOf.GD5ME_BlackMechShelterWait, 90, checkOverrideOnExpiry: true);

    internal static bool IsNearbyEnemy(Pawn pawn, Thing enemy) => enemy.Spawned && enemy.Map == pawn.Map &&
        enemy.HostileTo(pawn) && enemy is IAttackTarget target && !target.ThreatDisabled(pawn) &&
        enemy.Position.InHorDistOf(pawn.Position, ResponseRadius(pawn));

    private static Job WalkJob(IntVec3 cell)
    {
        Job job = JobMaker.MakeJob(ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk, cell);
        job.locomotionUrgency = LocomotionUrgency.Walk;
        job.expiryInterval = 2500;
        return job;
    }

    private static float ResponseRadius(Pawn pawn)
    {
        Verb verb = pawn.CurrentEffectiveVerb;
        return pawn.kindDef == GDDefOf.Mech_BlackScyther || verb == null || verb.verbProps.IsMeleeAttack
            ? MeleeResponseRange
            : Mathf.Clamp(verb.EffectiveRange * 0.66f, 2f, 20f);
    }

    private static Job TryGetAttackJob(Pawn pawn)
    {
        Thing target = FindAttackTarget(pawn);
        pawn.mindState.enemyTarget = null;
        if (target == null)
            return null;

        Job attack;
        if (pawn.kindDef == GDDefOf.Mech_BlackScyther)
        {
            attack = JobMaker.MakeJob(JobDefOf.AttackMelee, target);
            attack.maxNumMeleeAttacks = 1;
            attack.expiryInterval = 200;
        }
        else
        {
            Verb verb = pawn.TryGetAttackVerb(target, allowManualCastWeapons: true);
            if (verb == null || verb.verbProps.IsMeleeAttack || verb.ApparelPreventsShooting() || !verb.CanHitTarget(target))
                return null;
            attack = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
            attack.maxNumStaticAttacks = 2;
            attack.expiryInterval = 2000;
            attack.endIfCantShootTargetFromCurPos = true;
        }

        pawn.mindState.enemyTarget = target;
        return attack;
    }

    internal static Thing FindAttackTarget(Pawn pawn)
    {
        // 沿用殖民者“反击”的搜索条件和距离，由机型决定近战或远程。
        const TargetScanFlags flags = TargetScanFlags.NeedLOSToAll | TargetScanFlags.NeedReachableIfCantHitFromMyPos |
            TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable;
        return AttackTargetFinder.BestAttackTarget(pawn, flags, maxDist: ResponseRadius(pawn))?.Thing;
    }

    internal static Thing FindNearbyThreat(Pawn pawn)
    {
        Thing nearest = null;
        int distance = int.MaxValue;
        foreach (IAttackTarget target in pawn.Map.attackTargetsCache.GetPotentialTargetsFor(pawn))
        {
            Thing threat = target.Thing;
            int threatDistance = (threat.Position - pawn.Position).LengthHorizontalSquared;
            if (threatDistance < distance && FleeUtility.ShouldFleeFrom(threat, pawn, checkDistance: true, checkLOS: true))
            {
                nearest = threat;
                distance = threatDistance;
            }
        }

        return nearest;
    }
}

public sealed class JobDriver_BlackMechShelterWalk : JobDriver_Goto
{
    public override void Notify_PatherFailed() => EndJobWith(JobCondition.Incompletable);

    public override bool IsContinuation(Job nextJob) => job.targetA == nextJob.targetA &&
        job.locomotionUrgency == nextJob.locomotionUrgency;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        foreach (Toil toil in base.MakeNewToils())
        {
            toil.AddPreTickIntervalAction(delta =>
            {
                if (!job.exitMapOnArrival && job.locomotionUrgency == LocomotionUrgency.Walk &&
                    pawn.IsHashIntervalTick(30, delta) && ShelterBehavior.ShouldInterruptRepair(pawn))
                    pawn.jobs.CheckForJobOverride();
            });
            yield return toil;
        }
    }
}

public sealed class JobDriver_BlackMechShelterWait : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        Toil wait = ToilMaker.MakeToil(nameof(JobDriver_BlackMechShelterWait));
        wait.defaultCompleteMode = ToilCompleteMode.Never;
        wait.tickIntervalAction = delta =>
        {
            if (pawn.IsHashIntervalTick(30, delta) && ShelterBehavior.IsSheltering(pawn) &&
                ShelterBehavior.ShouldInterruptRepair(pawn))
                pawn.jobs.CheckForJobOverride();
        };
        yield return wait;
    }
}
