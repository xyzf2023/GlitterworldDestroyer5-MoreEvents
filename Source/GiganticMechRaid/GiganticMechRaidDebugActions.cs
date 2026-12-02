using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.GiganticMechRaid;

internal static class GiganticMechRaidDebugActions
{
    [DebugAction("闪毁5-更多事件", "极巨机械族袭击", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnRaid()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_GiganticMechRaid.DefName);
        Map map = Find.CurrentMap;
        if (incident?.Worker is not IncidentWorker_GiganticMechRaid worker)
            Messages.Message("极巨机械族袭击测试失败：请确认已启用闪融。", MessageTypeDefOf.RejectInput, false);
        else if (!MoreEventsMod.GiganticMechRaid.HasAvailableCandidates())
            Messages.Message("极巨机械族袭击测试失败：请至少启用一种已加载的极巨机械族。", MessageTypeDefOf.RejectInput, false);
        else if (map == null || (incident.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0)
            || !worker.TryExecute(new DebugIncidentParms { target = map, points = 10000f }))
            Messages.Message("极巨机械族袭击测试失败：当前地图无法生成机械族袭击队伍。", MessageTypeDefOf.RejectInput, false);
    }
}
