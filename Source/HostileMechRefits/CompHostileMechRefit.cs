using GD3;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class CompHostileMechRefit : ThingComp
{
    private enum Assignment { Unassigned, Pending, Finished }

    private Assignment assignment;

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        if (assignment == Assignment.Finished || parent is not Pawn pawn)
            return;

        if (!respawningAfterLoad)
        {
            assignment = !GDSettings.ReinforceNotApply && IsEligible(pawn)
                ? Assignment.Pending : Assignment.Unassigned;
        }

        // 正常入图先记录资格；读档只重新排入存档中已经待发放的机体。
        if (assignment == Assignment.Pending)
            pawn.Map.GetComponent<HostileMechRefitGroups>().Enqueue(this);
    }

    internal void FinishArrival(HostileMechRefitGroups groups)
    {
        if (assignment != Assignment.Pending || parent is not Pawn pawn || pawn.Map != groups.map)
            return;

        if (!IsEligible(pawn))
        {
            assignment = Assignment.Unassigned;
            return;
        }

        assignment = Assignment.Finished;
        groups.ApplyRefits(pawn);
    }

    // 废品袭击在步行入图和空投落地两种时序下都永久跳过本档配装。
    internal void Exclude() => assignment = Assignment.Finished;

    private static bool IsEligible(Pawn pawn)
    {
        return !pawn.Dead && Find.World.GetComponent<HostileMechRefitWorld>().Unlocked
            && (pawn.Faction?.HostileTo(Faction.OfPlayer) ?? pawn.HostileTo(Faction.OfPlayer));
    }

    public override void PostExposeData()
    {
        Scribe_Values.Look(ref assignment, "GD5ME_hostileRefitAssignment");
    }
}
