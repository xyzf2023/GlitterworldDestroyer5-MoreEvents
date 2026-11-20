using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.PassingLegion;

internal static class PassingLegionDebugActions
{
    [DebugAction("闪毁5-更多事件", "路过的守御军团：直接生成后续任务", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartAftermath()
    {
        string failure = PassingLegionAftermath.TryIssueQuest(Find.CurrentMap, debug: true);
        if (failure != null)
            Messages.Message($"守御军团后续任务测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }

    [DebugAction("闪毁5-更多事件", "路过的守御军团", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartPassingLegion()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_PassingLegion.IncidentDefName);
        string failure = incident?.Worker is IncidentWorker_PassingLegion worker
            ? worker.ExecuteDebug(Find.CurrentMap)
            : "未加载路过的守御军团事件，请检查闪拓是否启用。";
        if (failure != null)
            Messages.Message($"路过的守御军团测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
