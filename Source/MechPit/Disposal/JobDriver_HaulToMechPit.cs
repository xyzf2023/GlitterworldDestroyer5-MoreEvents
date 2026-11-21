using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

public sealed class JobDriver_HaulToMechPit : JobDriver
{
    private const TargetIndex LoadIndex = TargetIndex.A;
    private const TargetIndex PitIndex = TargetIndex.B;
    private const int DisposalDuration = 90;

    private Building_MechPit Pit => TargetThingB as Building_MechPit;
    private bool IsCarryingLoad => TargetThingA != null && pawn.carryTracker.CarriedThing == TargetThingA;

    public override string GetReport()
    {
        Thing load = TargetThingA;
        Building_MechPit pit = Pit;
        if (load == null || pit == null)
            return "GD5ME_MechPitHaulingFallback".Translate();

        return "GD5ME_MechPitHauling".Translate(load.Label, pit.LabelShort);
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(job.GetTarget(LoadIndex), job, errorOnFailed: errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(PitIndex);
        this.FailOnForbidden(PitIndex);
        this.FailOnDestroyedOrNull(LoadIndex);
        this.FailOn(() => Pit?.HasDisposalOrder(TargetThingC, TargetThingA) != true);

        yield return Toils_Goto.GotoThing(LoadIndex, PathEndMode.Touch, canGotoSpawnedParent: true)
            .FailOnForbidden(LoadIndex)
            .FailOnSomeonePhysicallyInteracting(LoadIndex)
            .FailOn(() => !Pit.CanCollectDisposalThing(TargetThingA));

        // 留着任务初始件数供其他搬运者计算在途量。
        Toil pickUp = Toils_Haul.StartCarryThing(LoadIndex, subtractNumTakenFromJobCount: false, canTakeFromInventory: true)
            .FailOnSelfAndParentsDespawnedOrNull(LoadIndex)
            .FailOnForbidden(LoadIndex)
            .FailOnSomeonePhysicallyInteracting(LoadIndex);
        pickUp.AddPreInitAction(() =>
        {
            // 按容器的范围检查接触位置。只在拾取前检查空手，拾取后目标 A 已经变成携带堆。
            if (!Pit.CanCollectDisposalThing(TargetThingA) || !pawn.CanReachImmediate(TargetThingA.SpawnedParentOrMe, PathEndMode.Touch)
                || job.count <= 0 || pawn.carryTracker.CarriedThing != null
                || pawn.carryTracker.AvailableStackSpace(TargetThingA.def) <= 0)
                EndJobWith(JobCondition.Incompletable);
        });
        yield return pickUp;

        // 原版拾取流程会改写目标 A，目标 C 仍指向拆堆前的来源。
        Toil trackLoad = Toils_General.Do(() => Pit.TrackDisposalLoad(TargetThingC, TargetThingA))
            .FailOn(() => !IsCarryingLoad);
        trackLoad.atomicWithPrevious = true;
        yield return trackLoad;

        yield return Toils_Goto.GotoThing(PitIndex, PathEndMode.Touch)
            .FailOn(() => !IsCarryingLoad);

        yield return Toils_General.Wait(DisposalDuration, PitIndex)
            .WithProgressBarToilDelay(PitIndex)
            .FailOnCannotTouch(PitIndex, PathEndMode.Touch)
            .FailOn(() => !IsCarryingLoad);

        yield return Toils_General.Do(() =>
        {
            if (!IsCarryingLoad || !Pit.TryDispose(TargetThingA))
                EndJobWith(JobCondition.Incompletable);
        }).FailOnCannotTouch(PitIndex, PathEndMode.Touch);
    }
}
