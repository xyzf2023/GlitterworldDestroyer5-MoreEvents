using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

public sealed partial class Building_MechPit
{
    [StaticConstructorOnStartup]
    private static class DisposalTextures
    {
        internal static readonly Texture2D DisposalIcon = ContentFinder<Texture2D>.Get("UI/Commands/EnterCave");
    }

    private static Texture2D DisposalIcon => DisposalTextures.DisposalIcon;
    private static Texture2D CancelDisposalIcon => TexCommand.ClearPrioritizedWork;

    // 主线程复用的临时容器，避免高频搜索弃置物品时反复分配字典与列表。
    private static readonly Dictionary<TransferableOneWay, int> TempInTransit = new();
    private static readonly Dictionary<Thing, int> TempNeeded = new();

    private List<TransferableOneWay> disposalOrders = new();
    private readonly Dictionary<Thing, TransferableOneWay> orderByThing = new();
    private bool notifiedDisposalStalled;

    internal bool HasDisposalOrders => disposalOrders.Count != 0;

    internal static bool CanDispose(Thing thing)
    {
        return thing is { Destroyed: false, def: { category: ThingCategory.Item, destroyable: true, destroyOnDrop: false } }
            && (thing is not Corpse corpse || (!corpse.Bugged && corpse.InnerPawn.Dead));
    }

    private void ClearDisposalOrders()
    {
        disposalOrders.Clear();
        orderByThing.Clear();
    }

    private void RebuildOrderIndex()
    {
        orderByThing.Clear();
        for (int i = 0; i < disposalOrders.Count; i++)
        {
            TransferableOneWay order = disposalOrders[i];
            List<Thing> things = order.things;
            for (int j = 0; j < things.Count; j++)
            {
                Thing thing = things[j];
                if (thing != null)
                    orderByThing[thing] = order;
            }
        }
    }

    internal List<TransferableOneWay> GetDisposalTransferables()
    {
        List<TransferableOneWay> result = new(disposalOrders.Count);
        for (int i = 0; i < disposalOrders.Count; i++)
        {
            TransferableOneWay copy = CopyDisposalOrder(disposalOrders[i]);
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
        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay transferable = transferables[i];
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
        RebuildOrderIndex();
        notifiedDisposalStalled = false;
    }

    private TransferableOneWay CopyDisposalOrder(TransferableOneWay order)
    {
        TransferableOneWay copy = new();
        List<Thing> things = order.things;
        for (int i = 0; i < things.Count; i++)
        {
            Thing thing = things[i];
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
        return thing != null && orderByThing.TryGetValue(thing, out TransferableOneWay order) ? order : null;
    }

    internal bool HasDisposalOrder(Thing source, Thing current)
    {
        return CanDispose(current) && (FindDisposalOrder(current) ?? FindDisposalOrder(source)) != null;
    }

    internal ThingCount FindDisposalLoad(Pawn pawn)
    {
        TempInTransit.Clear();
        TempNeeded.Clear();
        try
        {
            List<Pawn> playerPawns = Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            for (int i = 0; i < playerPawns.Count; i++)
            {
                Pawn worker = playerPawns[i];
                Job job = worker.CurJob;
                if (worker == pawn || !IsDisposalJob(job) || !CanDispose(job.targetA.Thing))
                    continue;

                TransferableOneWay order = FindDisposalOrder(job.targetA.Thing) ?? FindDisposalOrder(job.targetC.Thing);
                if (order != null)
                {
                    int count = Math.Min(job.count, job.targetA.Thing.stackCount);
                    TempInTransit[order] = TempInTransit.GetValueOrDefault(order) + count;
                }
            }

            bool hasUnspawned = false;
            for (int i = 0; i < disposalOrders.Count; i++)
            {
                TransferableOneWay order = disposalOrders[i];
                int remaining = order.CountToTransfer - TempInTransit.GetValueOrDefault(order);
                if (remaining <= 0)
                    continue;

                List<Thing> things = order.things;
                for (int j = 0; j < things.Count; j++)
                {
                    Thing thing = things[j];
                    if (CanCollectDisposalThing(thing))
                    {
                        TempNeeded[thing] = remaining;
                        if (!thing.Spawned)
                            hasUnspawned = true;
                    }
                }
            }

            if (TempNeeded.Count == 0)
                return default;

            return PickClosestDisposalLoad(pawn, TempNeeded, hasUnspawned);
        }
        finally
        {
            TempInTransit.Clear();
            TempNeeded.Clear();
        }
    }

    private ThingCount PickClosestDisposalLoad(Pawn pawn, Dictionary<Thing, int> needed, bool hasUnspawned)
    {
        bool CanTake(Thing thing) => needed.ContainsKey(thing) && pawn.CanReserve(thing) && !thing.IsForbidden(pawn)
            && pawn.carryTracker.MaxStackSpaceEver(thing.def) > 0;

        TraverseParms traverse = TraverseParms.For(pawn);
        Thing load = GenClosest.ClosestThingReachable(pawn.Position, Map, ThingRequest.ForGroup(ThingRequestGroup.HaulableEver),
            PathEndMode.Touch, traverse, validator: CanTake, customGlobalSearchSet: needed.Keys, lookInHaulSources: true);
        // 仅在待搬物包含容器内物品时，补查实际容器的外缘，避免纯地面物品二次全图搜索。
        if (load == null && hasUnspawned)
        {
            load = GenClosest.ClosestThing_Global(pawn.Position, needed.Keys, validator: thing => !thing.Spawned
                && CanTake(thing) && Map.reachability.CanReach(pawn.Position, thing.SpawnedParentOrMe, PathEndMode.Touch, traverse));
        }
        return load == null ? default : new ThingCount(load,
            Math.Min(needed[load], Math.Min(load.stackCount, pawn.carryTracker.MaxStackSpaceEver(load.def))));
    }

    internal void TrackDisposalLoad(Thing source, Thing carried)
    {
        // 拆堆会产生新引用，存档和重新编辑清单时也要认得正在搬运的这堆。
        TransferableOneWay order = FindDisposalOrder(source);
        if (order != null && carried != null)
        {
            if (!orderByThing.ContainsKey(carried))
                order.things.Add(carried);
            orderByThing[carried] = order;
        }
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
        orderByThing.Remove(discarded);
        order.ForceTo(order.CountToTransfer - count);
        if (order.CountToTransfer == 0 || !order.HasAnyThing)
        {
            for (int i = 0; i < order.things.Count; i++)
                orderByThing.Remove(order.things[i]);
            disposalOrders.Remove(order);
        }
        return true;
    }

    private void CancelDisposalOrders()
    {
        ClearDisposalOrders();
        if (!Spawned)
            return;

        List<Pawn> playerPawns = Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        for (int i = 0; i < playerPawns.Count; i++)
        {
            Pawn worker = playerPawns[i];
            if (IsDisposalJob(worker.CurJob))
                worker.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }
    }

    private void TickDisposalOrders()
    {
        for (int i = disposalOrders.Count - 1; i >= 0; i--)
        {
            TransferableOneWay order = disposalOrders[i];
            List<Thing> things = order.things;
            for (int j = things.Count - 1; j >= 0; j--)
            {
                Thing thing = things[j];
                if (!CanDispose(thing))
                {
                    things.RemoveAt(j);
                    if (thing != null)
                        orderByThing.Remove(thing);
                }
            }
            if (!order.HasAnyThing)
                disposalOrders.RemoveAt(i);
        }

        if (!HasDisposalOrders || notifiedDisposalStalled)
            return;

        List<Pawn> playerPawns = Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        // 第一趟先确认是否已有任何己方单位正在搬运，有则直接返回。
        for (int i = 0; i < playerPawns.Count; i++)
        {
            if (IsDisposalJob(playerPawns[i].CurJob))
                return;
        }

        // 第二趟一次性汇总待搬物品集合（此时已确认无人在途），供后续殖民者复用检查。
        TempNeeded.Clear();
        try
        {
            bool hasUnspawned = false;
            for (int i = 0; i < disposalOrders.Count; i++)
            {
                TransferableOneWay order = disposalOrders[i];
                if (order.CountToTransfer <= 0)
                    continue;
                List<Thing> things = order.things;
                for (int j = 0; j < things.Count; j++)
                {
                    Thing thing = things[j];
                    if (CanCollectDisposalThing(thing))
                    {
                        TempNeeded[thing] = order.CountToTransfer;
                        if (!thing.Spawned)
                            hasUnspawned = true;
                    }
                }
            }

            if (TempNeeded.Count > 0)
            {
                for (int i = 0; i < playerPawns.Count; i++)
                {
                    Pawn worker = playerPawns[i];
                    if (worker.IsColonist
                        && worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                        && worker.CanReach(this, PathEndMode.Touch, worker.NormalMaxDanger())
                        && PickClosestDisposalLoad(worker, TempNeeded, hasUnspawned).Thing != null)
                    {
                        return;
                    }
                }
            }
        }
        finally
        {
            TempNeeded.Clear();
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
            RebuildOrderIndex();
        }
    }
}
