using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ConstructionCrew;

internal static class ConstructionCrewDebugActions
{
    [DebugAction("闪毁5-更多事件", "机械族建设队", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartConstructionCrew()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_ConstructionCrew.IncidentDefName);
        string failure = incident?.Worker is IncidentWorker_ConstructionCrew worker
            ? worker.ExecuteDebug(Find.CurrentMap)
            : "未加载机械族建设队事件。";
        if (failure != null)
            Messages.Message($"机械族建设队测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
