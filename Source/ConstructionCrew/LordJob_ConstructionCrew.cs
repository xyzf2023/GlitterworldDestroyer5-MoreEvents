using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.ConstructionCrew;

public sealed class LordJob_ConstructionCrew : LordJob_PassingGroup
{
    private bool constructionScheduled;

    internal override int MaxExitPathFailures => 3;
    protected override string PlayerAttackMessageKey => "GD5ME.ConstructionCrew.PlayerAttack";
    protected override string PathBlockedMessageKey => "GD5ME.ConstructionCrew.PathBlocked";

    public LordJob_ConstructionCrew() { }

    public LordJob_ConstructionCrew(IntVec3 exitCell) : base(exitCell) { }

    protected override void OnNormalDeparture(Pawn pawn, Map map)
    {
        if (constructionScheduled || pawn.kindDef.defName != IncidentWorker_ConstructionCrew.BuilderKindName)
            return;

        constructionScheduled = true;
        map.GetComponent<ConstructionCrewAftermath>().Schedule();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref constructionScheduled, "constructionScheduled");
    }
}
