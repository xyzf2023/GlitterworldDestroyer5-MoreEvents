using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingLegion;

public sealed class IncidentWorker_PassingLegion : IncidentWorker
{
    internal const string IncidentDefName = "GD5ME_PassingLegion";
    internal const string CommanderKindName = "Mech_march";
    private const float MinimumWealth = 1000000f;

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

    protected override bool CanFireNowSub(IncidentParms parms) =>
        GetContext(parms, out Map map, out _, out _, out _) == null && PassingLegionRoute.HasRoute(map);

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        string failure = GetContext(parms, out Map map, out Faction hive, out PawnKindDef legion, out PawnKindDef escort);
        if (failure == null)
        {
            if (!PassingLegionRoute.TryFind(map, out IntVec3 entry, out IntVec3 exit, out IntVec3[] escortCells))
                failure = "地图边缘没有相距 50 格以内、相互可达且能容下整队入场的出入口。";
            else if (!SpawnGroup(parms, map, hive, legion, escort, entry, exit, escortCells))
                failure = "队伍未能完整入场。";
        }
        if (parms is DebugIncidentParms debug)
            debug.Failure = failure;
        return failure == null;
    }

    private string GetContext(IncidentParms parms, out Map map, out Faction hive,
        out PawnKindDef legion, out PawnKindDef escort)
    {
        map = parms.target as Map;
        hive = Faction.OfMechanoids;
        legion = DefDatabase<PawnKindDef>.GetNamedSilentFail(CommanderKindName);
        escort = DefDatabase<PawnKindDef>.GetNamedSilentFail("QCWF_ConstructionLegionHermitCrab");
        if (map == null || map.Disposed || map.Parent is not Settlement || map.ParentFaction != Faction.OfPlayer)
            return "当前地图不是玩家定居点。";
        if (hive == null || !hive.HostileTo(Faction.OfPlayer))
            return "当前世界缺少与玩家敌对的机械巢。";
        if (legion == null || escort == null)
            return "缺少守御军团或集群特供盾蟹的定义。";
        if (parms is not DebugIncidentParms && (map.wealthWatcher.WealthTotal < MinimumWealth || FiredTooRecently(map)))
            return "该定居点的财富不足，或事件仍在冷却。";
        if (map.lordManager.lords.Exists(group => group.LordJob is LordJob_PassingLegion))
            return "本次路过的守御军团仍在地图上。";
        return null;
    }

    private bool SpawnGroup(IncidentParms parms, Map map, Faction hive, PawnKindDef legion, PawnKindDef escort,
        IntVec3 entry, IntVec3 exit, IntVec3[] escortCells)
    {
        List<Pawn> pawns = new(escortCells.Length + 1);
        LordJob_PassingLegion travel = new(exit);
        bool complete = false;
        try
        {
            Rot4 rotation = Rot4.FromAngleFlat((exit - entry).AngleFlat);
            for (int i = 0; i <= escortCells.Length; i++)
            {
                IntVec3 cell = i == 0 ? entry : escortCells[i - 1];
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(i == 0 ? legion : escort, hive,
                    tile: map.Tile, forceGenerateNewPawn: true));
                if (pawn == null)
                    return false;
                pawns.Add(pawn);
                if (!PassingLegionFormation.IsSpawnCell(map, cell))
                    return false;
                pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
                GenSpawn.Spawn(pawn, cell, map, rotation);
                if (!pawn.Spawned || pawn.Map != map)
                    return false;
            }

            travel.InitializeRoute(pawns, map);
            Lord group = LordMaker.MakeNewLord(hive, travel, map, pawns);
            if (group == null || group.ownedPawns.Count != pawns.Count)
                return false;
            SendStandardLetter(parms, pawns[0]);
            // 沿用目标地图的原版事件记录。直接执行的普通事件亦从成功入场开始计时。
            if (parms is not DebugIncidentParms)
                map.StoryState.lastFireTicks[def] = Find.TickManager.TicksGame;
            complete = true;
            return true;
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
