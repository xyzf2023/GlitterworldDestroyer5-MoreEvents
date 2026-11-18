using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ScrapMechRaid;

internal static class ScrapMechRaidDebugActions
{
    [DebugAction("闪毁5-更多事件", "机械族…袭击？", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnScrapMechRaid()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail("GD5ME_ScrapMechRaid");
        if (incident?.Worker is not IncidentWorker_ScrapMechRaid worker)
        {
            Messages.Message("机械族…袭击？测试失败：事件定义未正确加载。",
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (!worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message("机械族…袭击？测试失败：当前地图或机械族编组无法生成这次袭击。",
                MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
