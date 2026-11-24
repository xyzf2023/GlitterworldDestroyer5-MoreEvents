using System.Collections.Generic;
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

    internal bool Complete
    {
        get
        {
            for (int i = 0; i < squads.Count; i++)
            {
                if (!squads[i].Complete)
                    return false;
            }
            return true;
        }
    }

    internal int Wave => wave;

    internal bool HasArrived
    {
        get
        {
            for (int i = 0; i < squads.Count; i++)
            {
                if (squads[i].HasArrived)
                    return true;
            }
            return false;
        }
    }

    internal LookTargets LookTargets(Map map)
    {
        List<GlobalTargetInfo> targets = new(squads.Count);
        for (int i = 0; i < squads.Count; i++)
        {
            if (squads[i].Entry.IsValid)
                targets.Add(new GlobalTargetInfo(squads[i].Entry, map));
        }
        return new LookTargets(targets);
    }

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

        List<LastStandDeployment.Edge> edges = new(2 * (map.Size.x + map.Size.z));
        LastStandDeployment.FillRealtimeEdges(map, edges);
        for (int i = edges.Count - 1; i >= 0; i--)
        {
            if (!HasOpenPathToDefender(map, edges[i].Cell, scytherCell, lancerCell))
                edges.RemoveAt(i);
        }

        Rand.PushState(Gen.HashCombineInt(seed, wave, 0, 2));
        try
        {
            edges.Shuffle();
        }
        finally
        {
            Rand.PopState();
        }

        List<LastStandDeployment.Edge> reserved = new();
        bool[] reservedSides = new bool[4];
        for (int p = 0; p < pending.Count; p++)
        {
            List<Squad> pendingSquads = pending[p].squads;
            for (int s = 0; s < pendingSquads.Count; s++)
            {
                Squad squad = pendingSquads[s];
                if (!squad.Complete && squad.Entry.IsValid)
                {
                    reserved.Add(new LastStandDeployment.Edge(squad.Entry, squad.Side));
                    reservedSides[squad.Side.AsInt] = true;
                }
            }
        }

        var next = new LastStandWaveDeployment
        {
            seed = seed,
            wave = wave,
            center = ShelterBehavior.GetJob(scytherCell.IsValid ? scyther : lancer).FixedCenter
        };
        for (int team = 0; team < rosters.Count; team++)
        {
            List<PawnKindDef> roster = rosters[team];
            if (roster.NullOrEmpty())
                return false;
            for (int k = 0; k < roster.Count; k++)
            {
                if (roster[k]?.race == null)
                    return false;
            }

            // 优先派往不同边缘。同一侧入场时拉开距离，只有可用边缘格不足时才共用入口。
            LastStandDeployment.Edge entry = SelectBestEdge(map, edges, roster[0].race, next.center, reserved, reservedSides);
            // 暂时没有入口时保留待部署队伍，沿用进场受阻的等待时间。
            if (entry.Cell.IsValid)
            {
                reserved.Add(entry);
                reservedSides[entry.Side.AsInt] = true;
            }
            next.squads.Add(new Squad(roster, entry));
        }
        deployment = next;
        return true;
    }

    private static LastStandDeployment.Edge SelectBestEdge(Map map, List<LastStandDeployment.Edge> edges,
        ThingDef leadRace, IntVec3 center, List<LastStandDeployment.Edge> reserved, bool[] reservedSides)
    {
        if (reserved.Count == 0)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                LastStandDeployment.Edge edge = edges[i];
                if (LastStandDeployment.CanSpawnRealtime(map, edge.Cell, leadRace, center))
                    return edge;
            }
            return NoEntry;
        }

        LastStandDeployment.Edge best = NoEntry;
        int bestTier = int.MaxValue;
        int bestMinDistSq = -1;
        for (int i = 0; i < edges.Count; i++)
        {
            LastStandDeployment.Edge edge = edges[i];
            int minDistSq = int.MaxValue;
            bool sameCell = false;
            for (int r = 0; r < reserved.Count; r++)
            {
                if (reserved[r].Cell == edge.Cell)
                {
                    sameCell = true;
                    minDistSq = 0;
                    break;
                }
                int distSq = (edge.Cell - reserved[r].Cell).LengthHorizontalSquared;
                if (distSq < minDistSq)
                    minDistSq = distSq;
            }

            int tier = (sameCell ? 2 : 0) + (reservedSides[edge.Side.AsInt] ? 1 : 0);
            if (tier > bestTier || (tier == bestTier && minDistSq <= bestMinDistSq))
                continue;
            if (!LastStandDeployment.CanSpawnRealtime(map, edge.Cell, leadRace, center))
                continue;

            best = edge;
            bestTier = tier;
            bestMinDistSq = minDistSq;
        }
        return best;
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
                : null;
            if ((cells == null || cells.Count == 0) && now - lastProgressTick >= ShiftAfter && now >= nextShiftTick)
            {
                // 拥堵或地形变化时限频查找最近的可用边缘：先按整数距离排序再检验，命中即止。
                nextShiftTick = now + ShiftAfter;
                IntVec3 origin = entry.IsValid ? entry : center;
                List<LastStandDeployment.Edge> allEdges = new(2 * (map.Size.x + map.Size.z));
                LastStandDeployment.FillRealtimeEdges(map, allEdges);
                allEdges.Sort((a, b) => (a.Cell - origin).LengthHorizontalSquared.CompareTo((b.Cell - origin).LengthHorizontalSquared));
                ThingDef leadRace = remaining[0].race;
                for (int i = 0; i < allEdges.Count; i++)
                {
                    LastStandDeployment.Edge alternate = allEdges[i];
                    if (!LastStandDeployment.CanSpawnRealtime(map, alternate.Cell, leadRace, center) ||
                        !HasOpenPathToDefender(map, alternate.Cell, scytherCell, lancerCell))
                        continue;

                    cells = TakeCells(map, alternate, center, scytherCell, lancerCell);
                    if (cells.Count == 0)
                        continue;
                    entry = alternate.Cell;
                    side = alternate.Side;
                    break;
                }
            }
            if (cells == null || cells.Count == 0)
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
            List<IntVec3> cells = new(BatchSize);
            bool allowRoofed = map.TileInfo.AllowRoofedEdgeWalkIn;
            bool horizontal = lane.Side == Rot4.North || lane.Side == Rot4.South;
            int targetCount = remaining.Count < BatchSize ? remaining.Count : BatchSize;

            // 沿边缘切线方向按 0, +1, -1, ..., ±LaneRadius 由近及远直接遍历，无需构造矩形与排序。
            for (int step = 0; step <= LaneRadius; step++)
            {
                if (step == 0)
                {
                    if (TryAccept(lane.Cell, checkSameAsLane: true))
                        return cells;
                }
                else
                {
                    IntVec3 pos = horizontal
                        ? new IntVec3(lane.Cell.x + step, 0, lane.Cell.z)
                        : new IntVec3(lane.Cell.x, 0, lane.Cell.z + step);
                    if (TryAccept(pos, checkSameAsLane: false))
                        return cells;

                    IntVec3 neg = horizontal
                        ? new IntVec3(lane.Cell.x - step, 0, lane.Cell.z)
                        : new IntVec3(lane.Cell.x, 0, lane.Cell.z - step);
                    if (TryAccept(neg, checkSameAsLane: false))
                        return cells;
                }
            }
            return cells;

            bool TryAccept(IntVec3 cell, bool checkSameAsLane)
            {
                if (!LastStandDeployment.IsValidRealtimeEdge(map, cell, lane.Side, allowRoofed) ||
                    !LastStandDeployment.CanSpawnRealtime(map, cell, remaining[cells.Count].race, center) ||
                    !HasOpenPathToDefender(map, cell, scytherCell, lancerCell) ||
                    (!checkSameAsLane && !LastStandDeployment.HasOpenPath(map, cell, lane.Cell)))
                    return false;

                cells.Add(cell);
                return cells.Count == targetCount;
            }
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
