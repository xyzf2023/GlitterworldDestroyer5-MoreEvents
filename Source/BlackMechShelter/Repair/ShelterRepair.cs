using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.BlackMechShelter;

[DefOf]
public static class ShelterRepairDefOf
{
    public static JobDef GD5ME_RepairShelteredMech;

    static ShelterRepairDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ShelterRepairDefOf));
}

internal static class ShelterRepairUtility
{
    internal static Hediff_Injury InjuryToHeal(Pawn target)
    {
        Hediff_Injury result = null;
        if (target?.health?.hediffSet == null)
            return null;
        foreach (Hediff hediff in target.health.hediffSet.hediffs)
            if (hediff is Hediff_Injury injury && (result == null || injury.Severity < result.Severity))
                result = injury;
        return result;
    }

    internal static AcceptanceReport CanWork(Pawn worker)
    {
        if (worker?.jobs == null || !MechanitorUtility.IsMechanitor(worker))
            return "GD5ME_ShelterRepairNeedsMechanitor".Translate();
        if (worker.WorkTypeIsDisabled(WorkTypeDefOf.Smithing))
            return "CannotPrioritizeWorkTypeDisabled".Translate(WorkTypeDefOf.Smithing.gerundLabel);
        if (!worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            return "IncapableOfCapacity".Translate(PawnCapacityDefOf.Manipulation.label, worker.Named("PAWN"));
        if (!(worker.GetStatValue(StatDefOf.MechRepairSpeed) > 0f))
            return "GD5ME_ShelterRepairNoSpeed".Translate();
        return true;
    }

    internal static bool CanAttend(Pawn worker, Pawn target)
    {
        return target != null && target.Spawned && !target.Dead && !target.IsBurning()
            && !target.IsFighting() && !IsFleeing(target)
            && !target.InAggroMentalState && !target.HostileTo(worker)
            && ShelterQuestPart.IsSheltered(target);
    }

    internal static AcceptanceReport CanOrderRepair(Pawn worker, Pawn target)
    {
        AcceptanceReport qualification = CanWork(worker);
        if (!qualification)
            return qualification;
        if (!CanAttend(worker, target) || ShelterBehavior.ShouldInterruptRepair(target))
            return "GD5ME_ShelterRepairUnsafe".Translate();
        if (InjuryToHeal(target) == null)
            return "GD5ME_ShelterRepairNoInjury".Translate();
        if (!worker.CanReach(target, PathEndMode.Touch, Danger.Deadly))
            return "NoPath".Translate().CapitalizeFirst();
        if (!worker.CanReserve(target))
        {
            Pawn reserver = target.Map.physicalInteractionReservationManager.FirstReserverOf(target);
            if (reserver == null || reserver == worker)
                reserver = target.Map.reservationManager.FirstRespectedReserver(target, worker);
            if (reserver != null && reserver != worker)
            {
                if (reserver.jobs?.curDriver is JobDriver_RepairShelteredMech repair && repair.IsRepairing(target))
                    return "GD5ME_ShelterBeingRepaired".Translate(reserver.LabelShort);
                return "ReservedBy".Translate(reserver.LabelShort, reserver);
            }
            return "GD5ME_ShelterRepairCannotReserve".Translate();
        }
        return true;
    }

    private static bool IsFleeing(Pawn pawn)
    {
        JobDef current = pawn.CurJobDef;
        return current != null && (current == JobDefOf.Flee || current == JobDefOf.FleeAndCower
            || current == JobDefOf.FleeAndCowerShort);
    }
}

public sealed class FloatMenuOptionProvider_RepairShelteredMech : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override bool MechanoidCanDo => true;

    protected override bool AppliesInt(FloatMenuContext context) => ModsConfig.BiotechActive
        && context.FirstSelectedPawn?.jobs != null;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (!ShelterQuestPart.IsSheltered(clickedPawn))
            yield break;

        Pawn worker = context.FirstSelectedPawn;
        AcceptanceReport report = ShelterRepairUtility.CanOrderRepair(worker, clickedPawn);
        if (!report)
        {
            yield return new FloatMenuOption("CannotRepairMech".Translate(clickedPawn.LabelShort)
                + ": " + report.Reason, null);
            yield break;
        }
        yield return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption("RepairThing".Translate(clickedPawn.LabelShort), () =>
            {
                AcceptanceReport current = ShelterRepairUtility.CanOrderRepair(worker, clickedPawn);
                if (!current)
                {
                    Messages.Message(current.Reason, clickedPawn, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Job job = JobMaker.MakeJob(ShelterRepairDefOf.GD5ME_RepairShelteredMech, clickedPawn);
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }), worker, new LocalTargetInfo(clickedPawn));
    }
}

public sealed class JobDriver_RepairShelteredMech : JobDriver
{
    private int ticksToNextRepair;
    private int forcedWaitId = -1;
    private Pawn Target => TargetThingA as Pawn;

    internal bool IsRepairing(Pawn visitor) =>
        Target == visitor && forcedWaitId >= 0 && visitor.CurJob?.loadID == forcedWaitId;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(Target, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOnForbidden(TargetIndex.A);
        this.FailOn(() => !ShelterRepairUtility.CanWork(pawn) || !ShelterRepairUtility.CanAttend(pawn, Target));
        this.FailOn(() => forcedWaitId >= 0 && Target?.jobs?.curJob?.loadID != forcedWaitId);
        this.FailOn(() => pawn.IsHashIntervalTick(30) && ShelterBehavior.ShouldInterruptRepair(Target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil wait = Toils_General.WaitWith(TargetIndex.A, int.MaxValue, maintainPosture: true, maintainSleep: true);
        wait.WithEffect(EffecterDefOf.MechRepairing, TargetIndex.A);
        wait.PlaySustainerOrSound(SoundDefOf.RepairMech_Touch);
        wait.AddPreInitAction(() => ticksToNextRepair = TicksPerHeal());
        Action initWait = wait.initAction;
        wait.initAction = () =>
        {
            if (ShelterBehavior.ShouldInterruptRepair(Target))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            initWait();
            forcedWaitId = Target.jobs?.curJob?.loadID ?? -1;
        };
        wait.handlingFacing = true;
        wait.tickIntervalAction = delta =>
        {
            ticksToNextRepair -= delta;
            if (ticksToNextRepair <= 0)
            {
                ShelterRepairUtility.InjuryToHeal(Target)?.Heal(1f);
                ticksToNextRepair = TicksPerHeal();
            }
            pawn.rotationTracker.FaceTarget(Target);
            pawn.skills?.Learn(SkillDefOf.Crafting, 0.05f * delta);
        };
        wait.AddFinishAction(() =>
        {
            if (forcedWaitId >= 0 && Target?.jobs?.curJob?.loadID == forcedWaitId)
                Target.jobs.EndCurrentJob(JobCondition.InterruptForced);
        });
        wait.AddEndCondition(() => ShelterRepairUtility.InjuryToHeal(Target) != null
            ? JobCondition.Ongoing : JobCondition.Succeeded);
        wait.activeSkill = () => SkillDefOf.Crafting;
        yield return wait;
    }

    private int TicksPerHeal() => Mathf.Max(1, Mathf.RoundToInt(120f / pawn.GetStatValue(StatDefOf.MechRepairSpeed)));

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref ticksToNextRepair, "ticksToNextRepair", 0);
        Scribe_Values.Look(ref forcedWaitId, "forcedWaitId", -1);
    }
}
