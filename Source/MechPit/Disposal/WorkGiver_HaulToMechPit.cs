using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

public sealed class WorkGiver_HaulToMechPit : WorkGiver_Scanner
{
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(MechPitDefOf.GD5ME_MechTunnel);
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return FindLoad(pawn, t).Thing != null;
    }

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        ThingCount load = FindLoad(pawn, t);
        if (load.Thing == null)
            return null;

        Job job = JobMaker.MakeJob(MechPitDefOf.GD5ME_DiscardIntoMechTunnel, load.Thing, t, load.Thing);
        job.count = load.Count;
        return job;
    }

    private static ThingCount FindLoad(Pawn pawn, Thing t)
    {
        if (t is not Building_MechPit pit || !pit.Spawned || pit.Map != pawn.Map || !pit.HasDisposalOrders
            || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
            || !pawn.CanReach(pit, PathEndMode.Touch, pawn.NormalMaxDanger()))
            return default;

        return pit.FindDisposalLoad(pawn);
    }
}
