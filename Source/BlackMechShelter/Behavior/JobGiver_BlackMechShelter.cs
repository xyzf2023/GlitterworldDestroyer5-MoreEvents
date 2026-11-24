using System.Collections.Generic;
using GD3;
using RimWorld;
using Verse;
using Verse.AI;
using xyzf.GD5ME.LastStand;

namespace xyzf.GD5ME.BlackMechShelter;

public sealed class JobGiver_BlackMechShelter : ThinkNode_JobGiver
{
    private const float CombatRange = 50f;
    private const float RetreatRange = 8f;

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (ShelterBehavior.GetJob(pawn) is not { } job)
            return null;

        if (job.Leaving)
        {
            if (ShelterBehavior.CanDigOnExit(pawn))
                return JobGiver_LastStandExit.Instance.Leave(pawn) ?? WaitJob();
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
            Thing target = job.ConsumeCachedScanTarget(combat: true) ?? FindAttackTarget(pawn);
            Job combatJob = TryGetAttackJob(pawn, target, allowApproach: true);
            if (combatJob != null)
                return combatJob;
        }

        if (!area.Contains(pawn.Position))
        {
            IntVec3 cell = area.FindReturnCell(pawn);
            return cell.IsValid ? WalkJob(cell) : WaitJob();
        }

        if (!job.CanFight)
        {
            Thing threat = job.ConsumeCachedScanTarget(combat: false) ?? FindNearbyThreat(pawn);
            if (threat != null)
            {
                IntVec3 cell = area.FindRetreatCell(pawn, threat, RetreatRange, onFoot: true);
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

    internal static bool IsCombatTargetInRange(Pawn pawn, Thing enemy) => enemy.Spawned && enemy.Map == pawn.Map &&
        enemy.HostileTo(pawn) && enemy is IAttackTarget target && !target.ThreatDisabled(pawn) &&
        enemy.Position.InHorDistOf(pawn.Position, CombatRange);

    private static Job WalkJob(IntVec3 cell)
    {
        Job job = JobMaker.MakeJob(ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk, cell);
        job.locomotionUrgency = LocomotionUrgency.Walk;
        job.expiryInterval = 2500;
        return job;
    }

    private static bool CanUseRangedVerb(Verb verb) => verb != null &&
        !verb.verbProps.IsMeleeAttack && !verb.ApparelPreventsShooting();

    internal static bool CanShootFromHere(Pawn pawn, Thing target)
    {
        Verb verb = pawn.TryGetAttackVerb(target, allowManualCastWeapons: true);
        return CanUseRangedVerb(verb) && verb.CanHitTarget(target);
    }

    internal static Job TryGetAttackJob(Pawn pawn, Thing target, bool allowApproach = false)
    {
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
            if (!CanUseRangedVerb(verb))
                return null;
            if (verb.CanHitTarget(target))
            {
                attack = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
                attack.maxNumStaticAttacks = 2;
                attack.expiryInterval = 2000;
                attack.endIfCantShootTargetFromCurPos = true;
            }
            else
            {
                attack = allowApproach ? TryGetApproachJob(pawn, target, verb) : null;
            }
        }

        if (attack != null)
            pawn.mindState.enemyTarget = target;
        return attack;
    }

    private static Job TryGetApproachJob(Pawn pawn, Thing target, Verb verb)
    {
        CastPositionRequest request = new()
        {
            caster = pawn,
            target = target,
            verb = verb,
            maxRangeFromTarget = verb.EffectiveRange
        };
        if (!CastPositionFinder.TryFindCastPosition(request, out IntVec3 destination))
            return null;

        Job approach = WalkJob(destination);
        approach.targetB = target;
        approach.locomotionUrgency = LocomotionUrgency.Jog;
        // 目标可能移动，限时重新估算射击站位。
        approach.expiryInterval = JobGiver_AIFightEnemy.ExpiryInterval_ShooterSucceeded.RandomInRange;
        return approach;
    }

    internal static Thing FindAttackTarget(Pawn pawn)
    {
        if (pawn.Map.attackTargetsCache.GetPotentialTargetsFor(pawn).Count == 0)
            return null;

        Verb verb = pawn.CurrentEffectiveVerb;
        if (verb == null || (pawn.kindDef != GDDefOf.Mech_BlackScyther && !CanUseRangedVerb(verb)))
            return null;

        // 近战由原版索敌检查能否接触目标，远程接敌只需要能抵达射击站位。
        const TargetScanFlags flags = TargetScanFlags.NeedLOSToAll | TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable;
        return AttackTargetFinder.BestAttackTarget(pawn, flags, maxDist: CombatRange)?.Thing;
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

    public override bool IsContinuation(Job nextJob) => job.targetA == nextJob.targetA && job.targetB == nextJob.targetB &&
        job.locomotionUrgency == nextJob.locomotionUrgency;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        foreach (Toil toil in base.MakeNewToils())
        {
            toil.AddPreTickIntervalAction(delta =>
            {
                if (job.targetB.Thing is { Spawned: true } target)
                {
                    if (pawn.IsHashIntervalTick(15, delta) && JobGiver_BlackMechShelter.CanShootFromHere(pawn, target))
                        EndJobWith(JobCondition.Succeeded);
                }
                else if (!job.exitMapOnArrival && job.locomotionUrgency == LocomotionUrgency.Walk &&
                    pawn.IsHashIntervalTick(30, delta) && ShelterBehavior.ShouldInterruptRepair(pawn))
                {
                    pawn.jobs.CheckForJobOverride();
                }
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
            if (pawn.IsHashIntervalTick(30, delta) && ShelterBehavior.ShouldInterruptWait(pawn))
                pawn.jobs.CheckForJobOverride();
        };
        yield return wait;
    }
}
