using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingGroups;

public abstract class LordJob_PassingGroup : LordJob
{
    private const string AssaultMemo = "GD5ME.PassingGroup.Assault";

    private static readonly HashSet<LordJob_PassingGroup> ActiveTransits = new();
    private static Game trackedGame;

    private IntVec3 exitCell = IntVec3.Invalid;
    private bool assaultPending;
    private Dictionary<int, IntVec3> nextWaypointByPawn = new();
    private IntVec3 exitWaypoint = IntVec3.Invalid;
    private Pawn departing;

    internal static bool HasActiveTransit => ActiveTransits.Count > 0 && ReferenceEquals(trackedGame, Current.Game);

    internal IntVec3 ExitCell => exitCell;
    internal bool IsTransiting => lord?.CurLordToil is LordToil_Transit;
    internal bool CanMarch => IsTransiting && !assaultPending;
    internal virtual int MaxExitPathFailures => 3;

    protected abstract string PlayerAttackMessageKey { get; }
    protected abstract string PathBlockedMessageKey { get; }

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;

    protected LordJob_PassingGroup() { }

    protected LordJob_PassingGroup(IntVec3 exitCell) => this.exitCell = exitCell;

    internal static void ClearSessionCache()
    {
        ActiveTransits.Clear();
        trackedGame = null;
    }

    private static void RegisterActiveTransit(LordJob_PassingGroup job)
    {
        Game game = Current.Game;
        if (!ReferenceEquals(trackedGame, game))
        {
            ActiveTransits.Clear();
            trackedGame = game;
        }
        ActiveTransits.Add(job);
    }

    private static void UnregisterActiveTransit(LordJob_PassingGroup job)
    {
        if (ReferenceEquals(trackedGame, Current.Game))
            ActiveTransits.Remove(job);
    }

    internal void InitializeRoute(List<Pawn> pawns, Map map)
    {
        IntVec3 exitInward = PassingGroupFormation.InwardWaypoint(map, exitCell);
        exitWaypoint = exitInward != exitCell ? exitInward : IntVec3.Invalid;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            // 从各自的出生格往地图内走，已在内侧的成员直接前往出口方向。
            IntVec3 inward = PassingGroupFormation.InwardWaypoint(map, pawn.Position);
            IntVec3 first = inward != pawn.Position ? inward : exitWaypoint;
            if (first.IsValid)
                nextWaypointByPawn.Add(pawn.thingIDNumber, first);
        }
    }

    internal bool CanReachExit(Pawn pawn) =>
        exitCell.InBounds(pawn.Map) && exitCell.OnEdge(pawn.Map) && exitCell.Standable(pawn.Map) &&
        pawn.CanReach(exitCell, PathEndMode.OnCell, Danger.Deadly);

    protected virtual void OnNormalDeparture(Pawn pawn, Map map) { }

    internal bool TryGetWaypoint(Pawn pawn, out IntVec3 waypoint) =>
        nextWaypointByPawn.TryGetValue(pawn.thingIDNumber, out waypoint);

    internal void AdvanceWaypoint(Pawn pawn, IntVec3 waypoint)
    {
        if (exitWaypoint.IsValid && waypoint != exitWaypoint)
            nextWaypointByPawn[pawn.thingIDNumber] = exitWaypoint;
        else
            nextWaypointByPawn.Remove(pawn.thingIDNumber);
    }

    protected bool IsLeavingThroughExit(Pawn pawn) => pawn == departing;

    internal void LeaveThroughExit(Pawn pawn)
    {
        if (!CanMarch || pawn.Position != exitCell)
            return;

        Map map = pawn.Map;
        departing = pawn;
        try
        {
            pawn.ExitMap(false, CellRect.WholeMap(map).GetClosestEdge(exitCell));
        }
        finally
        {
            departing = null;
        }

        if (!pawn.Spawned)
            OnNormalDeparture(pawn, map);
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
        !IsTransiting || (CanMarch && PassingGroupTravel.IsTravelEnemy(searcher, target));

    internal void NotifyPlayerAttack() => RequestAssault(PlayerAttackMessageKey);

    internal void NotifyPathBlocked() => RequestAssault(PathBlockedMessageKey);

    private void RequestAssault(string messageKey)
    {
        if (!CanMarch || lord.ownedPawns.Count == 0)
            return;

        // 先记录原因并发出消息，避免在伤害或寻路回调中改派正在执行的工作。
        assaultPending = true;
        Messages.Message(messageKey.Translate(), MessageTypeDefOf.ThreatBig);
    }

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        base.Notify_PawnLost(pawn, condition);
        if (pawn != null)
            nextWaypointByPawn.Remove(pawn.thingIDNumber);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        UnregisterActiveTransit(this);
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

        if (!HasActiveTransit || !ActiveTransits.Contains(this))
            RegisterActiveTransit(this);

        if (!GenTicks.IsTickInterval(15))
            return;

        List<Pawn> owned = lord.ownedPawns;
        JobDef walkDef = PassingGroupTravelDefOf.GD5ME_PassingGroupWalk;
        for (int i = 0; i < owned.Count; i++)
        {
            Pawn pawn = owned[i];
            Job curJob = pawn.CurJob;
            // 正在普通步行时不会持有攻击目标；敌方目标失效时及时终止已领取的攻击工作。
            if (curJob != null && curJob.def != walkDef && curJob.targetA.Thing is Pawn target
                && !PassingGroupTravel.IsTravelEnemy(pawn, target))
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            }
        }
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref exitCell, "exitCell", IntVec3.Invalid);
        Scribe_Values.Look(ref assaultPending, "assaultPending");
        Scribe_Values.Look(ref exitWaypoint, "exitWaypoint", IntVec3.Invalid);
        Scribe_Collections.Look(ref nextWaypointByPawn, "nextWaypointByPawn", LookMode.Value, LookMode.Value);
        nextWaypointByPawn ??= new();
        if (Scribe.mode == LoadSaveMode.PostLoadInit && IsTransiting)
            RegisterActiveTransit(this);
    }

    private sealed class LordToil_Transit : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;
        public override bool AllowSelfTend => false;

        public override void Init()
        {
            base.Init();
            if (lord?.LordJob is LordJob_PassingGroup transit)
                RegisterActiveTransit(transit);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (lord?.LordJob is LordJob_PassingGroup transit)
                UnregisterActiveTransit(transit);
        }

        public override void UpdateAllDuties()
        {
            LordJob_PassingGroup transit = (LordJob_PassingGroup)lord.LordJob;
            List<Pawn> owned = lord.ownedPawns;
            for (int i = 0; i < owned.Count; i++)
            {
                Pawn pawn = owned[i];
                if (pawn.mindState.duty?.def == PassingGroupTravelDefOf.GD5ME_PassingGroupTransit)
                    continue;

                pawn.mindState.duty = new PawnDuty(PassingGroupTravelDefOf.GD5ME_PassingGroupTransit, transit.ExitCell, radius: 40f);
                pawn.mindState.enemyTarget = null;
                if (pawn.CurJob != null)
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            }
        }
    }
}
