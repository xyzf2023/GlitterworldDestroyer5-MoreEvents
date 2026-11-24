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

    internal static bool CanWorkFast(Pawn worker) =>
        worker != null && MechanitorUtility.IsMechanitor(worker)
        && !worker.WorkTypeIsDisabled(WorkTypeDefOf.Smithing)
        && worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
        && worker.GetStatValue(StatDefOf.MechRepairSpeed) > 0f;

    internal static bool CanAttend(Pawn worker, Pawn target)
    {
        return target is { Spawned: true, Dead: false } && !target.IsBurning()
            && !target.IsFighting() && !target.InAggroMentalState && !target.HostileTo(worker)
            && ShelterBehavior.IsSheltering(target);
    }

    internal static AcceptanceReport CanOrderRepair(Pawn worker, Pawn target)
    {
        AcceptanceReport qualification = CanWork(worker);
        if (!qualification)
            return qualification;
        if (!CanAttend(worker, target) || ShelterBehavior.ShouldInterruptRepair(target))
            return "GD5ME_ShelterRepairUnsafe".Translate();
        if (!MechRepairUtility.CanRepair(target))
            return "GD5ME_ShelterRepairNotNeeded".Translate();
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
}

public sealed class FloatMenuOptionProvider_RepairShelteredMech : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    // 允许机械族进入外层筛选以兼容机械族机械师/机械族殖民者，在 AppliesInt 中过滤普通非机械师机械体。
    protected override bool MechanoidCanDo => true;

    protected override bool AppliesInt(FloatMenuContext context) =>
        context.FirstSelectedPawn is { jobs: not null } pawn
        && (!pawn.RaceProps.IsMechanoid || pawn.IsColonist || MechanitorUtility.IsMechanitor(pawn));

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (!ShelterBehavior.IsSheltering(clickedPawn))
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
        this.FailOn(() => !ShelterRepairUtility.CanAttend(pawn, Target));
        this.FailOn(() => pawn.IsHashIntervalTick(30) && !ShelterRepairUtility.CanWorkFast(pawn));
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
            if (!ShelterRepairUtility.CanWorkFast(pawn) || ShelterBehavior.ShouldInterruptRepair(Target))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            if (!MechRepairUtility.CanRepair(Target))
            {
                EndJobWith(JobCondition.Succeeded);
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
                Pawn target = Target;
                // 原版先修伤口和部位，轮到补武器时若生成失败，应结束本次工作。
                bool repairingWeapon = !target.health.hediffSet.hediffs.Exists(h => h is Hediff_Injury or Hediff_MissingPart);
                MechRepairUtility.RepairTick(target);
                if (repairingWeapon && MechRepairUtility.IsMissingWeapon(target))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (!MechRepairUtility.CanRepair(target))
                {
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }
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
        wait.activeSkill = () => SkillDefOf.Crafting;
        yield return wait;
    }

    private int TicksPerHeal() => Mathf.Max(1, Mathf.RoundToInt(40f / pawn.GetStatValue(StatDefOf.MechRepairSpeed)));

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref ticksToNextRepair, "ticksToNextRepair", 0);
        Scribe_Values.Look(ref forcedWaitId, "forcedWaitId", -1);
    }
}
