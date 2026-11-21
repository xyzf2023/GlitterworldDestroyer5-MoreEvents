using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CultivationRain;

internal static class CultivationRainDebugActions
{
    [DebugAction("闪毁5-更多事件", "谱育播雨", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartCultivationRain()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail("GD5ME_SeedreaperCultivationRain");
        string failure = incident?.Worker is IncidentWorker_SeedreaperCultivationRain worker
            ? worker.ExecuteDebug(Find.CurrentMap)
            : "未加载闪融专属事件「谱育播雨」。";
        if (failure != null)
            Messages.Message($"谱育播雨测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
