using System.Collections.Generic;
using GD3;
using RimWorld;
using Unity.Collections;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.BlackMechShelter;

internal sealed class CompShelterBehavior : ThingComp
{
    private PathRequest checkedPathRequest;

    internal static void Attach(Pawn pawn)
    {
        List<ThingComp> comps = pawn.AllComps;
        if (comps.Count > 0 && comps[0] is CompShelterBehavior)
            return;

        // 先于 GD5 的传送组件和原版寻路执行，仅改这只访客的组件实例。
        for (int i = 0; i < comps.Count; i++)
        {
            ThingComp original = comps[i];
            if (original.GetType() == typeof(CompTeleport_Attack))
            {
                var attack = (CompTeleport_Attack)original;
                comps[i] = new CompShelterTeleportAttack { parent = pawn, props = attack.props, ticks = attack.ticks };
            }
            else if (original.GetType() == typeof(CompTeleport_Defend))
            {
                var defend = (CompTeleport_Defend)original;
                comps[i] = new CompShelterTeleportDefend { parent = pawn, props = defend.props, ticks = defend.ticks };
            }
        }

        comps.Insert(0, new CompShelterBehavior { parent = pawn, props = new CompProperties() });
    }

    public override void CompTick()
    {
        if (parent is not Pawn { Spawned: true, Dead: false } pawn || ShelterBehavior.GetJob(pawn) is not { } job)
            return;

        // 反击模式激活时必然已完成抵达，无需构造庇护区即可直接核对当前战斗目标。
        if (job.CanFight)
        {
            checkedPathRequest = null;
            Thing enemy = pawn.mindState.enemyTarget;
            if (enemy != null && !JobGiver_BlackMechShelter.IsCombatTargetInRange(pawn, enemy))
                StopMoving(pawn);
            return;
        }

        ShelterArea area = new(pawn.Map, job);
        bool inside = !job.Leaving && area.Contains(pawn.Position);
        if (inside)
            job.Arriving = false;

        pawn.mindState.enemyTarget = null;
        // 原版寻路会主动攻击挡路的敌人，避战期间不启用这种碰撞反击。
        pawn.mindState.anyCloseHostilesRecently = false;
        // 现场撤离时由原版作业处理阻挡建筑。
        if (job.Leaving && ShelterBehavior.CanDigOnExit(pawn))
            return;
        Pawn_PathFollower pather = pawn.pather;
        if (!pather.Moving)
        {
            checkedPathRequest = null;
            return;
        }

        Building blocker = pather.nextCell.InBounds(pawn.Map) ? pather.nextCell.GetEdifice(pawn.Map) : null;
        if ((inside && pather.nextCell.IsValid && !area.Contains(pather.nextCell)) ||
            (blocker != null && pawn.HostileTo(blocker) && blocker.BlocksPawn(pawn)))
        {
            StopMoving(pawn);
            return;
        }

        PathRequest request = pather.curPathRequest;
        if (!inside || request == null || ReferenceEquals(request, checkedPathRequest))
            return;

        if (!request.TryGetPath(out PawnPath path) || path is not { Found: true })
            return;

        checkedPathRequest = request;
        if (!LeavesShelter(path, area))
            return;

        // 先允许原版寻路。路径绕到区外时，改用把区外标为不可通行的路径。
        using ShelterPathGrid grid = new(pawn.Map, area);
        PathFinder finder = pawn.Map.pathFinder;
        PawnPath alternative = finder.FindPathNow(request.Start, request.Target, request.TraverseParms,
            request.Tuning, request.EndMode, grid);
        // 若替代路径依然绕到区外，直接停步杜绝每刻重复全图重算。
        if (!alternative.Found || LeavesShelter(alternative, area))
        {
            alternative.Dispose();
            StopMoving(pawn);
            return;
        }

        PathRequest replacement = finder.CreateRequest(request.Start, request.Target, request.ExactDestination,
            request.TraverseParms, request.Tuning, request.EndMode, pawn);
        request.Dispose();
        replacement.Resolve(alternative);
        pather.curPathRequest = replacement;
        checkedPathRequest = replacement;
    }

    private static bool LeavesShelter(PawnPath path, ShelterArea area)
    {
        foreach (IntVec3 cell in path.NodesReversed)
        {
            if (!area.Contains(cell))
                return true;
        }

        return false;
    }

    private void StopMoving(Pawn pawn)
    {
        checkedPathRequest = null;
        pawn.mindState.enemyTarget = null;
        pawn.pather.StopDead();
        if (pawn.CurJob != null)
            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        pawn.jobs.StartJob(JobGiver_BlackMechShelter.WaitJob());
    }

    private sealed class ShelterPathGrid : PathRequest.IPathGridCustomizer, System.IDisposable
    {
        private readonly NativeArray<ushort> offsets;

        internal ShelterPathGrid(Map map, ShelterArea area)
        {
            int numCells = map.cellIndices.NumGridCells;
            NativeArray<ushort> grid = new(numCells, Allocator.TempJob);
            if (area.TryGetHomeArea(out Area_Home home))
            {
                for (int i = 0; i < numCells; i++)
                {
                    if (!home[i])
                        grid[i] = 10000;
                }
            }
            else
            {
                CellIndices indices = map.cellIndices;
                for (int i = 0; i < numCells; i++)
                {
                    if (!area.ContainsFast(indices.IndexToCell(i)))
                        grid[i] = 10000;
                }
            }
            offsets = grid;
        }

        public NativeArray<ushort> GetOffsetGrid() => offsets;

        public void Dispose() => offsets.Dispose();
    }
}

internal sealed class CompShelterTeleportAttack : CompTeleport_Attack
{
    public override void CompTick()
    {
        LordJob_BlackMechShelter job = ShelterBehavior.GetJob((Pawn)parent);
        if (job is { CanFight: false })
        {
            if (ticks > 0)
                ticks--;
            return;
        }

        if (job != null && ticks <= 0 && target == null)
            return;

        base.CompTick();
    }
}

internal sealed class CompShelterTeleportDefend : CompTeleport_Defend
{
    public override void CompTick()
    {
        Pawn pawn = (Pawn)parent;
        if (ShelterBehavior.GetJob(pawn) is not { CanFight: false } job)
        {
            base.CompTick();
            return;
        }

        if (ticks > 0)
        {
            ticks--;
            return;
        }

        if (job.Leaving || job.Arriving || !pawn.IsHashIntervalTick(80) || !AICanUse)
            return;

        Pawn threat = pawn.mindState.meleeThreat;
        if (threat == null || !FleeUtility.ShouldFleeFrom(threat, pawn, checkDistance: true, checkLOS: false))
            return;

        IntVec3 landing = new ShelterArea(pawn.Map, job).FindRetreatCell(pawn, threat, 24.9f, onFoot: false);
        if (landing.IsValid)
            TeleportTo(landing);
    }
}
