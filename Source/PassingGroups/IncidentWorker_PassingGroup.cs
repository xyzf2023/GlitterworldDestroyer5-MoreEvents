using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingGroups;

public abstract class IncidentWorker_PassingGroup<TLord> : IncidentWorker where TLord : LordJob_PassingGroup
{
    protected abstract float RequiredWealth { get; }
    protected abstract bool CanEnter(Map map, Faction hive);
    protected abstract string Enter(IncidentParms parms, Map map, Faction hive);
    protected virtual string PreparePawn(Pawn pawn, int index) => null;

    private sealed class DebugIncidentParms : IncidentParms
    {
        internal string Failure;
    }

    internal string ExecuteDebug(Map map)
    {
        if (!Prefs.DevMode)
            return "未启用开发者模式。";

        DebugIncidentParms parms = new() { target = map, forced = true };
        return TryExecute(parms) ? null : parms.Failure;
    }

    protected sealed override bool CanFireNowSub(IncidentParms parms) =>
        GetContext(parms, out Map map, out Faction hive) == null && CanEnter(map, hive);

    protected sealed override bool TryExecuteWorker(IncidentParms parms)
    {
        string failure = GetContext(parms, out Map map, out Faction hive) ?? Enter(parms, map, hive);
        if (parms is DebugIncidentParms debug)
            debug.Failure = failure;
        return failure == null;
    }

    private string GetContext(IncidentParms parms, out Map map, out Faction hive)
    {
        map = parms.target as Map;
        hive = Faction.OfMechanoids;
        if (map == null || map.Disposed || map.Parent is not Settlement || map.ParentFaction != Faction.OfPlayer)
            return "当前地图不是玩家定居点。";
        if (hive == null || hive.deactivated || !hive.HostileTo(Faction.OfPlayer))
            return "当前世界缺少与玩家敌对的机械巢。";
        if (parms is not DebugIncidentParms && (map.wealthWatcher.WealthTotal < RequiredWealth || FiredTooRecently(map)))
            return "该定居点的财富不足，或事件仍在冷却。";
        if (map.lordManager.lords.Exists(group => group.LordJob is TLord))
            return $"已有{def.label}在地图上。";
        return null;
    }

    protected const string NoRoute = "地图边缘没有相距 50 格以内、相互可达且能容下整队入场的出入口。";

    protected string SpawnGroup(IncidentParms parms, Map map, Faction hive, List<PawnKindDef> kinds,
        IntVec3 entry, IntVec3 exit, IntVec3[] followerCells, TLord travel)
    {
        List<Pawn> pawns = new(kinds.Count);
        bool complete = false;
        try
        {
            Rot4 rotation = Rot4.FromAngleFlat((exit - entry).AngleFlat);
            for (int i = 0; i < kinds.Count; i++)
            {
                IntVec3 cell = i == 0 ? entry : followerCells[i - 1];
                if (!PassingGroupFormation.IsSpawnCell(map, cell))
                    return "选定的入场位置已不可用。";
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kinds[i], hive,
                    tile: map.Tile, forceGenerateNewPawn: true));
                if (pawn == null)
                    return $"未能生成{kinds[i].LabelCap}。";
                pawns.Add(pawn);
                string failure = PreparePawn(pawn, i);
                if (failure != null)
                    return failure;
                pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
                GenSpawn.Spawn(pawn, cell, map, rotation);
                if (!pawn.Spawned || pawn.Map != map)
                    return "队伍未能完整入场。";
            }

            travel.InitializeRoute(pawns, map);
            Lord group = LordMaker.MakeNewLord(hive, travel, map, pawns);
            if (group == null || group.ownedPawns.Count != pawns.Count)
                return "队伍未能完整编组。";
            SendStandardLetter(parms, pawns[0]);
            // 每个事件从成功入场开始记录自己的冷却，开发测试不写入此记录。
            if (parms is not DebugIncidentParms)
                map.StoryState.lastFireTicks[def] = Find.TickManager.TicksGame;
            complete = true;
            return null;
        }
        finally
        {
            if (!complete)
            {
                if (travel.lord != null && map.lordManager.lords.Contains(travel.lord))
                    map.lordManager.RemoveLord(travel.lord);
                foreach (Pawn pawn in pawns)
                {
                    if (pawn.Discarded)
                        continue;
                    if (pawn.Spawned)
                        pawn.DeSpawn();
                    if (Find.WorldPawns.Contains(pawn))
                        Find.WorldPawns.RemovePawn(pawn);
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
                }
            }
        }
    }
}
