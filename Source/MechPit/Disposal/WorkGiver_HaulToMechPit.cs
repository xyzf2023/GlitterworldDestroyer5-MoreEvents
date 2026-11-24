using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

public sealed class WorkGiver_HaulToMechPit : WorkGiver_Scanner
{
    // 缓存同刻 HasJobOnThing 的结果供紧随其后的 JobOnThing 直接复用，避免双倍寻路搜索。
    private int cachedTick = -1;
    private Pawn cachedPawn;
    private Building_MechPit cachedPit;
    private ThingCount cachedLoad;

    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(MechPitDefOf.GD5ME_MechTunnel);
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        if (MechPitDefOf.GD5ME_MechTunnel == null || pawn.Map == null
            || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
        {
            return true;
        }

        List<Thing> pits = pawn.Map.listerThings.ThingsOfDef(MechPitDefOf.GD5ME_MechTunnel);
        for (int i = 0; i < pits.Count; i++)
        {
            if (pits[i] is Building_MechPit { Spawned: true, HasDisposalOrders: true })
                return false;
        }
        return true;
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_MechPit pit || !pit.Spawned || pit.Map != pawn.Map || !pit.HasDisposalOrders)
            return false;

        ThingCount load = pit.FindDisposalLoad(pawn);
        cachedTick = Find.TickManager.TicksGame;
        cachedPawn = pawn;
        cachedPit = pit;
        cachedLoad = load;
        return load.Thing != null;
    }

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_MechPit pit || !pit.Spawned || pit.Map != pawn.Map || !pit.HasDisposalOrders)
            return null;

        ThingCount load;
        if (cachedTick == Find.TickManager.TicksGame && cachedPawn == pawn && cachedPit == pit)
        {
            load = cachedLoad;
            cachedPawn = null;
            cachedPit = null;
            cachedLoad = default;
        }
        else
        {
            load = pit.FindDisposalLoad(pawn);
        }

        if (load.Thing == null)
            return null;

        Job job = JobMaker.MakeJob(MechPitDefOf.GD5ME_DiscardIntoMechTunnel, load.Thing, t, load.Thing);
        job.count = load.Count;
        return job;
    }
}
