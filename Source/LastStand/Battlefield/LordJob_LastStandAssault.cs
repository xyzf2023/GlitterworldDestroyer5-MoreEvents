using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.LastStand;

[DefOf]
public static class LastStandAssaultDefOf
{
    public static DutyDef GD5ME_LastStandAssault;

    static LastStandAssaultDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(LastStandAssaultDefOf));
}

public sealed class LordJob_LastStandAssault : LordJob
{
    private IntVec3 center;
    private Pawn scyther;
    private Pawn lancer;

    public LordJob_LastStandAssault()
    {
    }

    internal LordJob_LastStandAssault(IntVec3 center, Pawn scyther, Pawn lancer)
    {
        this.center = center;
        this.scyther = scyther;
        this.lancer = lancer;
    }

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;

    public override StateGraph CreateGraph()
    {
        StateGraph graph = new();
        graph.AddToil(new LordToil_LastStandAssault(center));
        return graph;
    }

    public override bool ShouldRemovePawn(Pawn pawn, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        if (condition == PawnLostCondition.Killed && Map.Parent is LastStandSite { Encounter: { Realtime: true } encounter })
            encounter.RecordFallenRaider(pawn);
    }

    internal Pawn PreferredDefender(Pawn pawn)
    {
        bool scytherValid = IsDefenderTargetable(pawn, scyther);
        bool lancerValid = IsDefenderTargetable(pawn, lancer);
        if (!scytherValid)
            return lancerValid && CanReachOrHit(pawn, lancer) ? lancer : null;
        if (!lancerValid)
            return CanReachOrHit(pawn, scyther) ? scyther : null;

        // 优先测试更近的守军，命中即直接返回，省去对远方守军的寻路与射界检查。
        Pawn closer = (scyther.Position - pawn.Position).LengthHorizontalSquared <= (lancer.Position - pawn.Position).LengthHorizontalSquared
            ? scyther : lancer;
        Pawn farther = closer == scyther ? lancer : scyther;
        if (CanReachOrHit(pawn, closer))
            return closer;
        return CanReachOrHit(pawn, farther) ? farther : null;
    }

    private static bool IsDefenderTargetable(Pawn pawn, Pawn defender) =>
        defender is { Spawned: true, Dead: false, Downed: false } && defender.Map == pawn.Map &&
        pawn.HostileTo(defender) && !defender.ThreatDisabled(pawn);

    private static bool CanReachOrHit(Pawn pawn, Pawn defender) =>
        pawn.CanReach(defender, PathEndMode.Touch, Danger.Deadly) ||
        pawn.TryGetAttackVerb(defender, allowManualCastWeapons: true, allowTurrets: true)?.CanHitTarget(defender) == true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref center, "center", IntVec3.Invalid);
        Scribe_References.Look(ref scyther, "scyther");
        Scribe_References.Look(ref lancer, "lancer");
    }

    private sealed class LordToil_LastStandAssault(IntVec3 center) : LordToil
    {
        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
                pawn.mindState.duty = new PawnDuty(LastStandAssaultDefOf.GD5ME_LastStandAssault, center)
                {
                    locomotion = LocomotionUrgency.Walk
                };
        }
    }
}

public sealed class JobGiver_LastStandAssault : JobGiver_AIFightEnemies
{
    public JobGiver_LastStandAssault()
    {
        chaseTarget = true;
        allowTurrets = true;
    }

    protected override Thing FindAttackTarget(Pawn pawn)
    {
        // 玩家近身截击时允许还手，其余时候优先进攻中央的黑衣机体。
        Pawn attacker = pawn.mindState.meleeThreat;
        if (attacker is { Spawned: true, Dead: false, Downed: false } && attacker.Map == pawn.Map &&
            attacker.Faction == Faction.OfPlayer && attacker.HostileTo(pawn) &&
            attacker.Position.AdjacentTo8WayOrInside(pawn.Position))
            return attacker;
        return (pawn.GetLord()?.LordJob as LordJob_LastStandAssault)?.PreferredDefender(pawn)
            ?? base.FindAttackTarget(pawn);
    }

    protected override Job TryGiveJob(Pawn pawn)
    {
        Job job = base.TryGiveJob(pawn);
        if (job == null)
            return null;

        // 原版警戒会重新自由选敌。能直接开火时使用原版定点射击，保持优先攻击选中的对手。
        if (job.def == JobDefOf.Wait_Combat && pawn.mindState.enemyTarget is Thing enemy &&
            pawn.TryGetAttackVerb(enemy, allowManualCastWeapons: true) is { IsMeleeAttack: false } gun &&
            !gun.ApparelPreventsShooting() && gun.CanHitTarget(enemy))
        {
            job.def = JobDefOf.AttackStatic;
            job.targetA = enemy;
            job.endIfCantShootTargetFromCurPos = true;
        }

        job.locomotionUrgency = LocomotionUrgency.Walk;
        return job;
    }
}
