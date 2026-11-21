using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using xyzf.GD5ME.BlackMechShelter;

namespace xyzf.GD5ME.LastStand;

internal sealed class LastStandWaveDeployment : IExposable
{
    private static readonly LastStandDeployment.Edge NoEntry = new(IntVec3.Invalid, Rot4.Invalid);

    private int seed, wave;
    private IntVec3 center;
    private List<Squad> squads = new();

    public LastStandWaveDeployment()
    {
    }

    internal bool Complete => squads.All(squad => squad.Complete);
    internal int Wave => wave;
    internal bool HasArrived => squads.Any(squad => squad.HasArrived);

    internal LookTargets LookTargets(Map map) =>
        new(squads.Where(squad => squad.Entry.IsValid).Select(squad => new GlobalTargetInfo(squad.Entry, map)));

    internal static bool TryCreate(Map map, int seed, int wave, IReadOnlyList<List<PawnKindDef>> rosters,
        Pawn scyther, Pawn lancer, IReadOnlyList<LastStandWaveDeployment> pending, out LastStandWaveDeployment deployment)
    {
        deployment = null;
        if (map is not { Disposed: false } || !LastStandBattlefield.CanDeploy ||
            wave < 0 || wave > LastStandForces.FinalWave)
            return false;

        IntVec3 scytherCell = DefenderCell(map, scyther);
        IntVec3 lancerCell = DefenderCell(map, lancer);
        if (!scytherCell.IsValid && !lancerCell.IsValid)
            return false;

        List<LastStandDeployment.Edge> edges;
        Rand.PushState(Gen.HashCombineInt(seed, wave, 0, 2));
        try
        {
            edges = LastStandDeployment.RealtimeEdges(map).InRandomOrder()
                .Where(edge => HasOpenPathToDefender(map, edge.Cell, scytherCell, lancerCell)).ToList();
        }
        finally
        {
            Rand.PopState();
        }
        List<LastStandDeployment.Edge> reserved = pending.SelectMany(item => item.squads)
            .Where(squad => !squad.Complete && squad.Entry.IsValid)
            .Select(squad => new LastStandDeployment.Edge(squad.Entry, squad.Side)).ToList();
        var next = new LastStandWaveDeployment
        {
            seed = seed,
            wave = wave,
            center = ShelterBehavior.GetJob(scytherCell.IsValid ? scyther : lancer).FixedCenter
        };
        for (int team = 0; team < rosters.Count; team++)
        {
            List<PawnKindDef> roster = rosters[team];
            if (roster.NullOrEmpty() || roster.Any(kind => kind?.race == null))
                return false;

            // 优先派往不同边缘。同一侧入场时拉开距离，只有可用边缘格不足时才共用入口。
            LastStandDeployment.Edge entry = edges
                .Where(edge => LastStandDeployment.CanSpawnRealtime(map, edge.Cell, roster[0].race, next.center))
                .OrderBy(edge => reserved.Any(other => other.Cell == edge.Cell))
                .ThenBy(edge => reserved.Any(other => other.Side == edge.Side))
                .ThenByDescending(edge => reserved.Count == 0 ? 0 :
                    reserved.Min(other => (edge.Cell - other.Cell).LengthHorizontalSquared))
                .FirstOrDefault(NoEntry);
            // 暂时没有入口时保留待部署队伍，沿用进场受阻的等待时间。
            if (entry.Cell.IsValid)
                reserved.Add(entry);
            next.squads.Add(new Squad(roster, entry));
        }
        deployment = next;
        return true;
    }

    private static IntVec3 DefenderCell(Map map, Pawn defender) =>
        LastStandBattlefield.IsDefender(defender, map) ? defender.Position : IntVec3.Invalid;

    private static bool HasOpenPathToDefender(Map map, IntVec3 from, IntVec3 scytherCell, IntVec3 lancerCell) =>
        (scytherCell.IsValid && LastStandDeployment.HasOpenPath(map, from, scytherCell)) ||
        (lancerCell.IsValid && LastStandDeployment.HasOpenPath(map, from, lancerCell));

    internal bool TryAdvance(Map map, Pawn scyther, Pawn lancer)
    {
        if (map is not { Disposed: false } || Faction.OfMechanoids is not { deactivated: false })
            return false;

        for (int team = 0; team < squads.Count; team++)
        {
            if (squads[team].TryAdvance(map, Gen.HashCombineInt(seed, wave, team, 1), center, scyther, lancer))
                continue;

            Log.Error($"[GD5ME] 背水一战第 {wave} 波第 {team + 1} 队无法继续从地图边缘进场。");
            return false;
        }
        return true;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref seed, "seed");
        Scribe_Values.Look(ref wave, "wave");
        Scribe_Values.Look(ref center, "center", IntVec3.Invalid);
        Scribe_Collections.Look(ref squads, "squads", LookMode.Deep);
    }

    private sealed class Squad : IExposable
    {
        private const int BatchSize = 6;
        private const int BatchInterval = 15;
        private const int LaneRadius = 6;
        private const int ShiftAfter = 60;
        private const int BlockedTimeout = GenDate.TicksPerHour;

        private List<PawnKindDef> remaining;
        private IntVec3 entry;
        private Rot4 side;
        private Lord assault;
        private int nextBatchTick, nextShiftTick, lastProgressTick, deployedCount;

        public Squad()
        {
        }

        internal Squad(List<PawnKindDef> roster, LastStandDeployment.Edge edge)
        {
            remaining = new List<PawnKindDef>(roster);
            entry = edge.Cell;
            side = edge.Side;
            lastProgressTick = Find.TickManager.TicksGame;
        }

        internal IntVec3 Entry => entry;
        internal Rot4 Side => side;
        internal bool Complete => remaining.Count == 0;
        internal bool HasArrived => deployedCount > 0;

        internal bool TryAdvance(Map map, int seed, IntVec3 center, Pawn scyther, Pawn lancer)
        {
            int now = Find.TickManager.TicksGame;
            if (Complete || now < nextBatchTick)
                return true;
            nextBatchTick = now + BatchInterval;

            IntVec3 scytherCell = DefenderCell(map, scyther);
            IntVec3 lancerCell = DefenderCell(map, lancer);
            if (!scytherCell.IsValid && !lancerCell.IsValid)
                return now - lastProgressTick < BlockedTimeout;

            List<IntVec3> cells = entry.IsValid
                ? TakeCells(map, new LastStandDeployment.Edge(entry, side), center, scytherCell, lancerCell)
                : [];
            if (cells.Count == 0 && now - lastProgressTick >= ShiftAfter && now >= nextShiftTick)
            {
                // 拥堵或地形变化时限频查找最近的可用边缘。
                nextShiftTick = now + ShiftAfter;
                IntVec3 origin = entry.IsValid ? entry : center;
                foreach (LastStandDeployment.Edge alternate in LastStandDeployment.RealtimeEdges(map)
                    .Where(edge => LastStandDeployment.CanSpawnRealtime(map, edge.Cell, remaining[0].race, center) &&
                        HasOpenPathToDefender(map, edge.Cell, scytherCell, lancerCell))
                    .OrderBy(edge => (edge.Cell - origin).LengthHorizontalSquared))
                {
                    cells = TakeCells(map, alternate, center, scytherCell, lancerCell);
                    if (cells.Count == 0)
                        continue;
                    entry = alternate.Cell;
                    side = alternate.Side;
                    break;
                }
            }
            if (cells.Count == 0)
                return now - lastProgressTick < BlockedTimeout;

            if (!LastStandBattlefield.TryDeployRealtimeBatch(map, Gen.HashCombineInt(seed, deployedCount), remaining,
                cells, center, scyther, lancer, ref assault))
                return false;

            remaining.RemoveRange(0, cells.Count);
            deployedCount += cells.Count;
            lastProgressTick = now;
            return true;
        }

        private List<IntVec3> TakeCells(Map map, LastStandDeployment.Edge lane, IntVec3 center,
            IntVec3 scytherCell, IntVec3 lancerCell)
        {
            var candidates = LastStandDeployment.RealtimeEdges(map, lane, LaneRadius)
                .Select(edge => edge.Cell).OrderBy(cell => (cell - lane.Cell).LengthHorizontalSquared);
            List<IntVec3> cells = new(BatchSize);
            foreach (IntVec3 cell in candidates)
            {
                if (!LastStandDeployment.CanSpawnRealtime(map, cell, remaining[cells.Count].race, center) ||
                    !HasOpenPathToDefender(map, cell, scytherCell, lancerCell) ||
                    !LastStandDeployment.HasOpenPath(map, cell, lane.Cell))
                    continue;

                cells.Add(cell);
                if (cells.Count == BatchSize || cells.Count == remaining.Count)
                    break;
            }
            return cells;
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref remaining, "remaining", LookMode.Def);
            Scribe_Values.Look(ref entry, "entry", IntVec3.Invalid);
            Scribe_Values.Look(ref side, "side", Rot4.Invalid);
            Scribe_References.Look(ref assault, "assault");
            Scribe_Values.Look(ref nextBatchTick, "nextBatchTick");
            Scribe_Values.Look(ref nextShiftTick, "nextShiftTick");
            Scribe_Values.Look(ref lastProgressTick, "lastProgressTick");
            Scribe_Values.Look(ref deployedCount, "deployedCount");
        }
    }
}
