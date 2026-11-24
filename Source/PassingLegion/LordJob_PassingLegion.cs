using Verse;
using Verse.AI.Group;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.PassingLegion;

public sealed class LordJob_PassingLegion : LordJob_PassingGroup
{
    private bool commanderPassed;

    protected override string PlayerAttackMessageKey => "GD5ME.PassingLegion.PlayerAttack";
    protected override string PathBlockedMessageKey => "GD5ME.PassingLegion.PathBlocked";

    public LordJob_PassingLegion() { }

    public LordJob_PassingLegion(IntVec3 exitCell) : base(exitCell) { }

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        base.Notify_PawnLost(pawn, condition);
        if (!CanMarch)
            return;
        if (IsLeavingThroughExit(pawn) && pawn.kindDef.defName == IncidentWorker_PassingLegion.CommanderKindName &&
            condition == PawnLostCondition.ExitedMap)
            commanderPassed = true;
        // 原版在此回调前移除成员。等最后一员离队，仍在过境的队伍才算顺利通过。
        if (commanderPassed && lord.ownedPawns.Count == 0)
            lord.Map.GetComponent<PassingLegionAftermath>().Schedule();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref commanderPassed, "commanderPassed");
    }
}
