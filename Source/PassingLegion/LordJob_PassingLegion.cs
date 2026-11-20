using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingLegion;

public sealed class LordJob_PassingLegion : LordJob
{
    private const string AssaultMemo = "GD5ME.PassingLegion.Assault";
    private IntVec3 exitCell = IntVec3.Invalid;
    private bool assaultPending;
    private Dictionary<int, IntVec3> nextWaypointByPawn = new();
    private IntVec3 exitWaypoint = IntVec3.Invalid;
    private bool commanderPassed;
    private Pawn departing;

    internal IntVec3 ExitCell => exitCell;
    internal bool IsTransiting => lord?.CurLordToil is LordToil_Transit;
    internal bool CanMarch => IsTransiting && !assaultPending;

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;

    public LordJob_PassingLegion() { }

    public LordJob_PassingLegion(IntVec3 exitCell) => this.exitCell = exitCell;

    internal void InitializeRoute(List<Pawn> pawns, Map map)
    {
        IntVec3 exitInward = PassingLegionFormation.InwardWaypoint(map, exitCell);
        exitWaypoint = exitInward != exitCell ? exitInward : IntVec3.Invalid;
        foreach (Pawn pawn in pawns)
        {
            // 从各自的出生格往地图内走，已在内侧的成员直接前往出口方向。
            IntVec3 inward = PassingLegionFormation.InwardWaypoint(map, pawn.Position);
            IntVec3 first = inward != pawn.Position ? inward : exitWaypoint;
            if (first.IsValid)
                nextWaypointByPawn.Add(pawn.thingIDNumber, first);
        }
    }

    internal bool CanReachExit(Pawn pawn) =>
        exitCell.InBounds(pawn.Map) && exitCell.OnEdge(pawn.Map) && exitCell.Standable(pawn.Map) &&
        pawn.CanReach(exitCell, PathEndMode.OnCell, Danger.Deadly);

    internal bool TryGetWaypoint(Pawn pawn, out IntVec3 waypoint) =>
        nextWaypointByPawn.TryGetValue(pawn.thingIDNumber, out waypoint);

    internal void AdvanceWaypoint(Pawn pawn, IntVec3 waypoint)
    {
        if (exitWaypoint.IsValid && waypoint != exitWaypoint)
            nextWaypointByPawn[pawn.thingIDNumber] = exitWaypoint;
        else
            nextWaypointByPawn.Remove(pawn.thingIDNumber);
    }

    internal void LeaveThroughExit(Pawn pawn)
    {
        if (!CanMarch || pawn.Position != exitCell)
            return;
        departing = pawn;
        try
        {
            pawn.ExitMap(false, CellRect.WholeMap(pawn.Map).GetClosestEdge(exitCell));
        }
        finally
        {
            departing = null;
        }
    }

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        if (!CanMarch)
            return;
        if (pawn == departing && pawn.kindDef.defName == IncidentWorker_PassingLegion.CommanderKindName &&
            condition == PawnLostCondition.ExitedMap)
            commanderPassed = true;
        // 原版在此回调前移除成员。等最后一员离队，仍在过境的队伍才算顺利通过。
        if (commanderPassed && lord.ownedPawns.Count == 0)
            lord.Map.GetComponent<PassingLegionAftermath>().Schedule();
    }

    public override StateGraph CreateGraph()
    {
        StateGraph graph = new();
        LordToil_Transit transit = new();
        LordToil_AssaultColony assault = new();
        graph.AddToil(transit);
        graph.AddToil(assault);

        Transition transition = new(transit, assault);
        transition.AddTrigger(new Trigger_Memo(AssaultMemo));
        graph.AddTransition(transition);
        return graph;
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing target) =>
        !IsTransiting || (CanMarch && PassingLegionTravel.IsTravelEnemy(searcher, target));

    internal void NotifyPlayerAttack() => RequestAssault("GD5ME.PassingLegion.PlayerAttack");

    internal void NotifyPathBlocked() => RequestAssault("GD5ME.PassingLegion.PathBlocked");

    private void RequestAssault(string messageKey)
    {
        if (!CanMarch || lord.ownedPawns.Count == 0)
            return;

        // 先记录原因并发出消息，避免在伤害或寻路回调中改派正在执行的工作。
        assaultPending = true;
        Messages.Message(messageKey.Translate(), MessageTypeDefOf.ThreatBig);
    }

    public override void LordJobTick()
    {
        if (assaultPending)
        {
            lord.ReceiveMemo(AssaultMemo);
            assaultPending = false;
        }

        if (!CanMarch)
            return;
        foreach (Pawn pawn in lord.ownedPawns)
        {
            // 敌方单位被收服或脱离地图后，终止已经领取的攻击工作。
            if (pawn.CurJob?.targetA.Thing is Pawn target && !PassingLegionTravel.IsTravelEnemy(pawn, target))
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref exitCell, "exitCell", IntVec3.Invalid);
        Scribe_Values.Look(ref assaultPending, "assaultPending");
        Scribe_Values.Look(ref commanderPassed, "commanderPassed");
        Scribe_Values.Look(ref exitWaypoint, "exitWaypoint", IntVec3.Invalid);
        Scribe_Collections.Look(ref nextWaypointByPawn, "nextWaypointByPawn", LookMode.Value, LookMode.Value);
        nextWaypointByPawn ??= new();
    }

    private sealed class LordToil_Transit : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;
        public override bool AllowSelfTend => false;

        public override void UpdateAllDuties()
        {
            LordJob_PassingLegion transit = (LordJob_PassingLegion)lord.LordJob;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn.mindState.duty?.def == PassingLegionTravelDefOf.GD5ME_PassingLegionTransit)
                    continue;

                pawn.mindState.duty = new PawnDuty(PassingLegionTravelDefOf.GD5ME_PassingLegionTransit, transit.ExitCell, radius: 40f);
                pawn.mindState.enemyTarget = null;
                if (pawn.CurJob != null)
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            }
        }
    }
}
