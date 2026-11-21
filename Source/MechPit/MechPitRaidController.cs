using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace xyzf.GD5ME.MechPit;

public sealed class MechPitRaidController : MapComponent, IThingHolder
{
    private List<Raid> raids = new();

    public MechPitRaidController(Map map) : base(map)
    {
    }

    internal bool StartRaid(IntVec3 center, CellRect pitRect, Faction faction, Pawn leader,
        IEnumerable<Pawn> followers)
    {
        if (faction == null || !center.InBounds(map) || !CanQueue(leader))
            return false;

        Raid raid = new(this);
        if (!raid.Prepare(center, pitRect, faction, leader, followers))
            return false;

        raids.Add(raid);
        return true;
    }

    private static bool CanQueue(Pawn pawn) => pawn is { Destroyed: false, Spawned: false, Dead: false };

    public override void MapComponentTick()
    {
        int tick = Find.TickManager.TicksGame;
        for (int i = raids.Count - 1; i >= 0; i--)
        {
            if (raids[i].Tick(tick))
                raids.RemoveAt(i);
        }
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref raids, "raids", LookMode.Deep, this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            raids ??= new List<Raid>();
    }

    public IThingHolder ParentHolder => map;

    public ThingOwner GetDirectlyHeldThings() => null;

    public void GetChildHolders(List<IThingHolder> outChildren) => outChildren.AddRange(raids);

    private sealed class Raid : IExposable, IThingHolder
    {
        private const int LeaderDelay = 450;
        private const int EmergenceDuration = 600;
        private const int DefaultFollowerInterval = 30;

        private readonly MechPitRaidController controller;
        private ThingOwner<Pawn> pending;
        private List<Pawn> airborne = new();
        private Faction faction;
        private Lord lord;
        private IntVec3 pitCenter;
        private CellRect launchRect;
        private int landingRadius;
        private int followerInterval;
        private int nextLaunchTick;
        private bool leaderLaunched;
        private bool followersStarted;

        private Map Map => controller.map;

        public Raid(MechPitRaidController controller)
        {
            this.controller = controller;
            pending = new ThingOwner<Pawn>(this, false, LookMode.Deep);
        }

        public bool Prepare(IntVec3 center, CellRect pitRect, Faction raidFaction, Pawn leader,
            IEnumerable<Pawn> followers)
        {
            // 先取快照，调用方可能从同一个持有容器枚举随行单位。
            List<Pawn> followerPawns = followers?.ToList();
            if (!pending.TryAddOrTransfer(leader, false))
                return false;

            if (followerPawns != null)
            {
                foreach (Pawn pawn in followerPawns)
                {
                    if (CanQueue(pawn) && pawn.holdingOwner != pending)
                        pending.TryAddOrTransfer(pawn, false);
                }
            }

            pitCenter = center;
            launchRect = pitRect.ContractedBy(2).ClipInsideMap(Map);
            landingRadius = pitRect.Width / 2 + 1;
            faction = raidFaction;
            int followerCount = pending.Count - 1;
            followerInterval = followerCount > 0
                ? Math.Max(1, (EmergenceDuration.TicksToSeconds() / followerCount).SecondsToTicks())
                : DefaultFollowerInterval;
            nextLaunchTick = Find.TickManager.TicksGame + LeaderDelay;
            return true;
        }

        public bool Tick(int tick)
        {
            if (!leaderLaunched)
            {
                if (tick < nextLaunchTick)
                    return false;

                leaderLaunched = true;
                LaunchNext();
                return false;
            }

            // 飞行器仍持有单位时尚未落地；失去飞行器或死亡的单位也不再阻塞队列。
            airborne.RemoveAll(IsFlightOver);

            if (pending.Any && tick >= nextLaunchTick && (followersStarted || airborne.Count == 0))
            {
                nextLaunchTick = tick + Math.Max(1, followerInterval);
                if (LaunchNext() && !followersStarted)
                {
                    followersStarted = true;
                    NotifyFollowersArriving();
                }
            }

            if (pending.Any || airborne.Count > 0)
                return false;

            if (lord?.LordJob is LordJob_MechPitAssault job)
                job.FinishReinforcements();
            return true;
        }

        private bool IsFlightOver(Pawn pawn)
        {
            return pawn == null || pawn.Destroyed || pawn.Dead || pawn.Spawned
                || pawn.ParentHolder is not PawnFlyer { Spawned: true } flyer || flyer.Map != Map;
        }

        private bool LaunchNext()
        {
            if (!pending.Any)
                return false;

            Pawn pawn = pending[0];
            pending.Remove(pawn);
            if (!CanQueue(pawn))
                return false;

            if (CellFinder.TryFindRandomCellNear(pitCenter, Map, landingRadius, IsLandingCell,
                out IntVec3 destination))
            {
                IntVec3 origin = launchRect.Width > 0 && launchRect.Height > 0 ? launchRect.RandomCell : pitCenter;
                // 从坑内坐标直接交给飞行器，避免为起跳临时把单位注册到不可站立的坑格。
                pawn.Position = origin;
                // 单位首次生成到地图时才创建朝向追踪器，起跳前直接按原版规则设置朝向。
                if (destination != origin)
                    pawn.Rotation = Pawn_RotationTracker.RotFromAngleBiased((destination - origin).ToVector3().AngleFlat());
                PawnFlyer flyer = PawnFlyer.MakeFlyer(MechPitDefOf.GD5ME_MechTunnelFlyer, pawn, destination,
                    null, null, overrideStartVec: origin.ToVector3() + new Vector3(0f, 0f, -1f));
                if (flyer.FlyingPawn == pawn)
                {
                    GenSpawn.Spawn(flyer, origin, Map, flyer.Rotation);
                    if (flyer.Spawned)
                    {
                        airborne.Add(pawn);
                        AddToLord(pawn);
                        return true;
                    }
                    flyer.GetDirectlyHeldThings().Remove(pawn);
                }
                flyer.Destroy();
            }
            else
            {
                destination = FindFallbackLandingCell();
            }

            // 坑口被堵时改为在可站立的格子直接出现，整张地图都无可用格时清理该单位。
            if (CanQueue(pawn) && destination.IsValid)
            {
                GenSpawn.Spawn(pawn, destination, Map, Rot4.South);
                if (pawn.Spawned)
                {
                    AddToLord(pawn);
                    return true;
                }
            }
            if (CanQueue(pawn) && !Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
            return false;
        }

        private bool IsLandingCell(IntVec3 cell) => cell.InBounds(Map) && !cell.Fogged(Map)
            && cell.Walkable(Map) && !cell.Impassable(Map);

        private IntVec3 FindFallbackLandingCell()
        {
            IntVec3 nearest = IntVec3.Invalid;
            int nearestDistance = int.MaxValue;
            foreach (IntVec3 cell in Map.AllCells)
            {
                int distance = (cell - pitCenter).LengthHorizontalSquared;
                if (distance < nearestDistance && IsLandingCell(cell))
                {
                    nearest = cell;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        private void AddToLord(Pawn pawn)
        {
            if (lord == null || !Map.lordManager.lords.Contains(lord))
                lord = LordMaker.MakeNewLord(faction, new LordJob_MechPitAssault(), Map);

            // 原版飞行器落地时会立即尝试接工作，所以在飞行器入地图后就分配职责。
            pawn.GetLord()?.RemovePawn(pawn);
            lord.AddPawn(pawn);
        }

        private void NotifyFollowersArriving()
        {
            TargetInfo target = new(pitCenter, Map);
            SoundDef sound = ModsConfig.AnomalyActive
                ? DefDatabase<SoundDef>.GetNamedSilentFail("Pawn_Fleshbeast_EmergeFromPitGate")
                : null;
            sound ??= DefDatabase<SoundDef>.GetNamedSilentFail("Tunnel_End");
            sound?.PlayOneShot(SoundInfo.InMap(target));
            Find.LetterStack.ReceiveLetter("GD5ME_MechPitAttackLabel".Translate(), "GD5ME_MechPitAttackText".Translate(),
                LetterDefOf.ThreatBig, target, faction);
        }

        public IThingHolder ParentHolder => controller;

        public ThingOwner GetDirectlyHeldThings() => pending;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, pending);
        }

        public void ExposeData()
        {
            // 待出单位只由地图队列深存储，飞行中的单位由原版飞行器深存储。
            Scribe_Deep.Look(ref pending, "pending", this);
            Scribe_Collections.Look(ref airborne, "airborne", LookMode.Reference);
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref lord, "lord");
            Scribe_Values.Look(ref pitCenter, "pitCenter");
            Scribe_Values.Look(ref launchRect, "launchRect");
            Scribe_Values.Look(ref landingRadius, "landingRadius");
            Scribe_Values.Look(ref followerInterval, "followerInterval", DefaultFollowerInterval);
            Scribe_Values.Look(ref nextLaunchTick, "nextLaunchTick");
            Scribe_Values.Look(ref leaderLaunched, "leaderLaunched");
            Scribe_Values.Look(ref followersStarted, "followersStarted");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 旧队列在暴君起跳时写入集结期限，用它恢复旧存档的首领出坑阶段。
                int legacyAssaultDeadline = -1;
                Scribe_Values.Look(ref legacyAssaultDeadline, "assaultDeadline", -1);
                leaderLaunched |= legacyAssaultDeadline >= 0;
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pending ??= new ThingOwner<Pawn>(this, false, LookMode.Deep);
                airborne ??= new List<Pawn>();
            }
        }
    }
}

public sealed class LordJob_MechPitAssault : LordJob
{
    private bool reinforcementsPending = true;
    private bool refreshDutiesAfterLoad;

    public override bool AddFleeToil => false;

    public override bool CanAutoAddPawns => false;

    public override bool ShouldExistWithoutPawns => reinforcementsPending;

    public override StateGraph CreateGraph()
    {
        StateGraph graph = new();
        graph.AddToil(new LordToil_MechPitAssault());
        return graph;
    }

    public override void LordJobTick()
    {
        if (!refreshDutiesAfterLoad)
            return;

        // 存在旧版集结职责时，等地图和队伍初始化后再改派为进攻。
        refreshDutiesAfterLoad = false;
        lord.CurLordToil.UpdateAllDuties();
    }

    internal void FinishReinforcements()
    {
        reinforcementsPending = false;
        if (lord.ownedPawns.Count == 0)
            lord.lordManager.RemoveLord(lord);
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref reinforcementsPending, "reinforcementsPending", true);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            refreshDutiesAfterLoad = true;
    }

    private sealed class LordToil_MechPitAssault : LordToil
    {
        public override void UpdateAllDuties()
        {
            DutyDef duty = MechPitDefOf.GD5ME_MechTunnelAssault;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn.mindState == null || pawn.mindState.duty?.def == duty)
                    continue;

                pawn.mindState.duty = new PawnDuty(duty);
                if (pawn.Spawned && pawn.CurJob != null)
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }
    }
}
