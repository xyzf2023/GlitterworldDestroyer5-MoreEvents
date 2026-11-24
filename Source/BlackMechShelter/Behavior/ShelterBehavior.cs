using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;
using xyzf.GD5ME.LastStand;

namespace xyzf.GD5ME.BlackMechShelter;

internal static class ShelterBehavior
{
    private static readonly CachedTexture AvoidIcon = new("GD5ME/UI/Commands/BlackMechShelter/AvoidCombat");
    private static readonly CachedTexture FightIcon = new("GD5ME/UI/Commands/BlackMechShelter/FightBack");

    internal static bool Start(Pawn pawn, IntVec3? fixedCenter = null, bool combat = false)
    {
        if (GetJob(pawn) is { Leaving: false })
            return true;
        if (pawn is not { Spawned: true, Dead: false, Faction: not null } || pawn.GetLord() != null)
            return false;

        LordJob_BlackMechShelter job = new()
        {
            FixedCenter = fixedCenter ?? IntVec3.Invalid,
            Combat = combat,
            Arriving = !fixedCenter.HasValue
        };
        ShelterArea area = new(pawn.Map, job);
        if (!area.Contains(pawn.Position) && !area.FindReturnCell(pawn).IsValid)
            return false;

        LordMaker.MakeNewLord(pawn.Faction, job, pawn.Map, [pawn]);
        CompShelterBehavior.Attach(pawn);
        ResetOrders(pawn);
        return true;
    }

    internal static bool IsSheltering(Pawn pawn) => pawn is { Spawned: true } && GetJob(pawn) is { Leaving: false };

    internal static Gizmo CombatGizmo(Pawn pawn)
    {
        if (pawn is not { Spawned: true } || GetJob(pawn) is not { Leaving: false } job)
            return null;

        bool combat = job.Combat;
        return new Command_Action
        {
            defaultLabel = (combat ? "GD5ME_ShelterFight" : "GD5ME_ShelterAvoid").Translate(),
            defaultDesc = (combat ? "GD5ME_ShelterFightDesc" : "GD5ME_ShelterAvoidDesc").Translate(),
            icon = combat ? FightIcon.Texture : AvoidIcon.Texture,
            action = () => SetCombat(pawn, !combat)
        };
    }

    internal static bool ShouldInterruptRepair(Pawn pawn) =>
        pawn is { Spawned: true } && GetJob(pawn) is { } job && ShouldInterrupt(pawn, job);

    internal static bool ShouldInterruptWait(Pawn pawn) =>
        pawn is { Spawned: true } && GetJob(pawn) is { Leaving: false } job && ShouldInterrupt(pawn, job);

    private static bool ShouldInterrupt(Pawn pawn, LordJob_BlackMechShelter job)
    {
        if (job.Leaving || (pawn.CurJob?.def == ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk &&
            pawn.CurJob.locomotionUrgency == LocomotionUrgency.Jog))
            return true;

        bool combat = job.CanFight;
        Thing target = combat ? JobGiver_BlackMechShelter.FindAttackTarget(pawn)
            : JobGiver_BlackMechShelter.FindNearbyThreat(pawn);
        if (target == null)
            return false;

        // 缓存本次命中的目标，供紧随其后的同刻 CheckForJobOverride 直接复用，避免双倍索敌。
        job.CacheScanTarget(combat, target);
        return true;
    }

    internal static bool SetCombat(Pawn pawn, bool combat)
    {
        if (GetJob(pawn) is not { Leaving: false } job)
            return false;

        if (job.Combat != combat)
        {
            job.Combat = combat;
            ResetOrders(pawn);
            if (!combat && pawn is { Spawned: true, Dead: false, Downed: false })
                TryReturnByTeleport(pawn, job);
        }

        return true;
    }

    internal static bool Leave(Pawn pawn)
    {
        if (GetJob(pawn) is not { } job)
            return false;
        if (!job.Leaving)
        {
            job.Leaving = true;
            ResetOrders(pawn);
        }

        return true;
    }

    internal static LordJob_BlackMechShelter GetJob(Pawn pawn) => pawn?.GetLord()?.LordJob as LordJob_BlackMechShelter;

    // 地点在任务结束后仍区分待回收的后台地图与玩家已接手的现场。
    internal static bool CanDigOnExit(Pawn pawn) => pawn.Map?.Parent is LastStandSite { BackgroundActive: false };

    private static void ResetOrders(Pawn pawn)
    {
        pawn.mindState.enemyTarget = null;
        pawn.pather.StopDead();
        pawn.jobs.ClearQueuedJobs();
        if (pawn.CurJob != null)
            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        if (pawn.stances.curStance is Stance_Warmup)
            pawn.stances.CancelBusyStanceHard();
    }

    private static void TryReturnByTeleport(Pawn pawn, LordJob_BlackMechShelter job)
    {
        Map map = pawn.Map;
        ShelterArea area = new(map, job);
        if (area.Contains(pawn.Position))
            return;

        IntVec3 landing = area.FindReturnCell(pawn, onFoot: false);
        if (!landing.IsValid)
            return;

        SoundDefOf.Psycast_Skip_Entry.PlayOneShot(new TargetInfo(pawn.Position, map));
        PlayTeleportEffect(pawn.Position, map);
        FleckMaker.ConnectingLine(pawn.DrawPos, landing.ToVector3(), GD3.GDDefOf.PsycastPsychicLine, map, 1f);
        pawn.Position = landing;
        pawn.Notify_Teleported();
        job.Arriving = false;
        PlayTeleportEffect(landing, map);
        SoundDefOf.Psycast_Skip_Exit.PlayOneShot(new TargetInfo(landing, map));
        CompAbilityEffect_Teleport.SendSkipUsedSignal(landing, pawn);
    }

    private static void PlayTeleportEffect(IntVec3 cell, Map map)
    {
        Effecter effect = EffecterDefOf.Skip_Entry.Spawn(cell, map, 1f);
        TargetInfo target = new(cell, map);
        effect.Trigger(target, target);
        effect.Cleanup();
    }
}

public sealed class LordJob_BlackMechShelter : LordJob
{
    internal bool Combat;
    internal bool Leaving;
    internal bool Arriving = true;
    internal IntVec3 FixedCenter = IntVec3.Invalid;
    internal IntVec3 FallbackCenter = IntVec3.Invalid;

    private int cachedScanTick = -1;
    private bool cachedScanCombat;
    private Thing cachedScanTarget;

    internal bool CanFight => Combat && !Leaving && !Arriving;

    internal void CacheScanTarget(bool combat, Thing target)
    {
        cachedScanTick = Find.TickManager.TicksGame;
        cachedScanCombat = combat;
        cachedScanTarget = target;
    }

    internal Thing ConsumeCachedScanTarget(bool combat)
    {
        if (cachedScanTick != Find.TickManager.TicksGame || cachedScanCombat != combat)
            return null;

        Thing target = cachedScanTarget;
        cachedScanTarget = null;
        cachedScanTick = -1;
        return target is { Spawned: true } ? target : null;
    }

    public override bool AddFleeToil => false;
    public override bool AllowStartNewGatherings => false;
    public override bool CanAutoAddPawns => false;

    public override StateGraph CreateGraph()
    {
        StateGraph graph = new();
        graph.AddToil(new LordToil_BlackMechShelter());
        return graph;
    }

    public override bool ShouldRemovePawn(Pawn pawn, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref Combat, "combat");
        Scribe_Values.Look(ref Leaving, "leaving");
        Scribe_Values.Look(ref Arriving, "arriving", true);
        Scribe_Values.Look(ref FixedCenter, "fixedCenter", IntVec3.Invalid);
        Scribe_Values.Look(ref FallbackCenter, "fallbackCenter", IntVec3.Invalid);
    }

    private sealed class LordToil_BlackMechShelter : LordToil
    {
        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
                pawn.mindState.duty = new PawnDuty(ShelterBehaviorDefOf.GD5ME_BlackMechShelter);
        }
    }
}

// 原版读档会按种族 Def 重建组件，因此在地图初始化后恢复任务访客的运行时组件。
public sealed class BlackMechShelterBehaviorMapComponent(Map map) : MapComponent(map)
{
    public override void FinalizeInit()
    {
        foreach (Lord lord in map.lordManager.lords)
        {
            if (lord.LordJob is not LordJob_BlackMechShelter)
                continue;
            foreach (Pawn pawn in lord.ownedPawns)
                CompShelterBehavior.Attach(pawn);
        }
    }
}

[DefOf]
public static class ShelterBehaviorDefOf
{
    public static DutyDef GD5ME_BlackMechShelter;
    public static JobDef GD5ME_BlackMechShelterWalk;
    public static JobDef GD5ME_BlackMechShelterWait;

    static ShelterBehaviorDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ShelterBehaviorDefOf));
}
