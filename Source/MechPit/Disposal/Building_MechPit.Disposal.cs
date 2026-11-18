using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

public sealed partial class Building_MechPit
{
    private static Texture2D DisposalIcon => ContentFinder<Texture2D>.Get("UI/Commands/EnterCave");
    private static Texture2D CancelDisposalIcon => TexCommand.ClearPrioritizedWork;

    private List<TransferableOneWay> disposalOrders = new();
    private bool notifiedDisposalStalled;

    internal bool HasDisposalOrders => disposalOrders.Count != 0;

    internal static bool CanDispose(Thing thing)
    {
        return thing is { Destroyed: false, def: { category: ThingCategory.Item, destroyable: true, destroyOnDrop: false } }
            && (thing is not Corpse corpse || (!corpse.Bugged && corpse.InnerPawn.Dead));
    }

    internal List<TransferableOneWay> GetDisposalTransferables()
    {
        List<TransferableOneWay> result = new();
        foreach (TransferableOneWay order in disposalOrders)
        {
            TransferableOneWay copy = CopyDisposalOrder(order);
            if (copy.HasAnyThing)
                result.Add(copy);
        }
        return result;
    }

    internal void SetDisposalTransferables(List<TransferableOneWay> transferables)
    {
        if (!Spawned)
            return;

        List<TransferableOneWay> orders = new();
        foreach (TransferableOneWay transferable in transferables)
        {
            if (transferable.CountToTransfer <= 0)
                continue;

            TransferableOneWay order = CopyDisposalOrder(transferable);
            order.ForceTo(Math.Min(order.CountToTransfer, order.MaxCount));
            if (order.CountToTransfer > 0)
                orders.Add(order);
        }

        if (orders.Count == 0)
        {
            CancelDisposalOrders();
            return;
        }

        disposalOrders = orders;
        notifiedDisposalStalled = false;
    }

    private TransferableOneWay CopyDisposalOrder(TransferableOneWay order)
    {
        TransferableOneWay copy = new();
        foreach (Thing thing in order.things)
        {
            if (CanCollectDisposalThing(thing) || IsDisposalCargo(thing))
                copy.things.Add(thing);
        }
        copy.ForceTo(order.CountToTransfer);
        return copy;
    }

    internal bool CanCollectDisposalThing(Thing thing)
    {
        return CanDispose(thing) && thing.MapHeld == Map && (thing.Spawned
            || (thing.ParentHolder is IHaulSource { HaulSourceEnabled: true } && !ThingOwnerUtility.AnyParentIs<Pawn>(thing)));
    }

    private bool IsDisposalCargo(Thing thing)
    {
        return CanDispose(thing) && thing.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn.Map == Map
            && IsDisposalJob(carrier.pawn.CurJob) && carrier.pawn.CurJob.targetA.Thing == thing;
    }

    private bool IsDisposalJob(Job job)
    {
        return job != null && job.def == MechPitDefOf.GD5ME_DiscardIntoMechTunnel && job.targetB.Thing == this;
    }

    private TransferableOneWay FindDisposalOrder(Thing thing)
    {
        return thing == null ? null : disposalOrders.Find(order => order.things.Contains(thing));
    }

    internal bool HasDisposalOrder(Thing source, Thing current)
    {
        return CanDispose(current) && (FindDisposalOrder(current) ?? FindDisposalOrder(source)) != null;
    }

    internal ThingCount FindDisposalLoad(Pawn pawn)
    {
        Dictionary<TransferableOneWay, int> inTransit = new();
        foreach (Pawn worker in Map.mapPawns.AllPawnsSpawned)
        {
            Job job = worker.CurJob;
            if (worker == pawn || !IsDisposalJob(job) || !CanDispose(job.targetA.Thing))
                continue;

            TransferableOneWay order = FindDisposalOrder(job.targetA.Thing) ?? FindDisposalOrder(job.targetC.Thing);
            if (order != null)
            {
                int count = Math.Min(job.count, job.targetA.Thing.stackCount);
                inTransit[order] = inTransit.GetValueOrDefault(order) + count;
            }
        }

        Dictionary<Thing, int> needed = new();
        foreach (TransferableOneWay order in disposalOrders)
        {
            int remaining = order.CountToTransfer - inTransit.GetValueOrDefault(order);
            if (remaining <= 0)
                continue;

            foreach (Thing thing in order.things)
            {
                if (CanCollectDisposalThing(thing))
                    needed[thing] = remaining;
            }
        }

        if (needed.Count == 0)
            return default;

        bool CanTake(Thing thing) => needed.ContainsKey(thing) && pawn.CanReserve(thing) && !thing.IsForbidden(pawn)
            && pawn.carryTracker.MaxStackSpaceEver(thing.def) > 0;

        TraverseParms traverse = TraverseParms.For(pawn);
        Thing load = GenClosest.ClosestThingReachable(pawn.Position, Map, ThingRequest.ForGroup(ThingRequestGroup.HaulableEver),
            PathEndMode.Touch, traverse, validator: CanTake, customGlobalSearchSet: needed.Keys, lookInHaulSources: true);
        // 全图搜索可能把容器内的物品按中心格处理，这里补查实际容器的外缘。
        load ??= GenClosest.ClosestThing_Global(pawn.Position, needed.Keys, validator: thing => !thing.Spawned
            && CanTake(thing) && Map.reachability.CanReach(pawn.Position, thing.SpawnedParentOrMe, PathEndMode.Touch, traverse));
        return load == null ? default : new ThingCount(load,
            Math.Min(needed[load], Math.Min(load.stackCount, pawn.carryTracker.MaxStackSpaceEver(load.def))));
    }

    internal void TrackDisposalLoad(Thing source, Thing carried)
    {
        // 拆堆会产生新引用，存档和重新编辑清单时也要认得正在搬运的这堆。
        TransferableOneWay order = FindDisposalOrder(source);
        if (order != null && !order.things.Contains(carried))
            order.things.Add(carried);
    }

    internal bool TryDispose(Thing carried)
    {
        if (!Spawned || !IsDisposalCargo(carried))
            return false;

        TransferableOneWay order = FindDisposalOrder(carried);
        if (order == null)
            return false;

        int count = Math.Min(order.CountToTransfer, carried.stackCount);
        if (count <= 0)
            return false;

        // 以送达这一刻的清单为准，超出的部分继续留在搬运者手里，由任务结束流程放下。
        Thing discarded = count == carried.stackCount ? carried : carried.SplitOff(count);
        discarded.Destroy(DestroyMode.Vanish);
        if (!discarded.Destroyed)
        {
            if (discarded != carried && !carried.TryAbsorbStack(discarded, respectStackLimit: false))
                GenPlace.TryPlaceThing(discarded, carried.PositionHeld, Map, ThingPlaceMode.Near);
            return false;
        }

        order.things.Remove(discarded);
        order.ForceTo(order.CountToTransfer - count);
        if (order.CountToTransfer == 0 || !order.HasAnyThing)
            disposalOrders.Remove(order);
        return true;
    }

    private void CancelDisposalOrders()
    {
        disposalOrders.Clear();
        if (!Spawned)
            return;

        foreach (Pawn worker in Map.mapPawns.AllPawnsSpawned)
        {
            if (IsDisposalJob(worker.CurJob))
                worker.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }
    }

    private void TickDisposalOrders()
    {
        foreach (TransferableOneWay order in disposalOrders)
            order.things.RemoveAll(thing => !CanDispose(thing));
        disposalOrders.RemoveAll(order => !order.HasAnyThing);

        if (!HasDisposalOrders || notifiedDisposalStalled)
            return;

        foreach (Pawn worker in Map.mapPawns.AllPawnsSpawned)
        {
            if (IsDisposalJob(worker.CurJob) || (worker.IsColonist
                && worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                && worker.CanReach(this, PathEndMode.Touch, worker.NormalMaxDanger())
                && FindDisposalLoad(worker).Thing != null))
                return;
        }

        notifiedDisposalStalled = true;
        Messages.Message("MessageCantLoadMoreIntoPortal".Translate(Label, Faction.OfPlayer.def.pawnsPlural,
            disposalOrders[0].AnyThing), this, MessageTypeDefOf.CautionInput);
    }

    private void ExposeDisposalOrders()
    {
        Scribe_Collections.Look(ref disposalOrders, "disposalOrders", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            disposalOrders ??= new();
            disposalOrders.RemoveAll(order => order == null || !order.HasAnyThing || order.CountToTransfer <= 0);
        }
    }
}
