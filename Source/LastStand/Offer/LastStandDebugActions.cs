using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandDebugActions
{
    [DebugAction("闪毁5-更多事件", "背水一战", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartLastStand()
    {
        if (!Prefs.DevMode)
            return;

        string failure = QuestNode_Root_LastStand.TryIssueForDebug(Find.CurrentMap);
        if (failure != null)
            Messages.Message($"背水一战测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }

    [DebugAction("闪毁5-更多事件", "背水一战：查看后台战场", allowedGameStates = AllowedGameStates.Playing)]
    private static void ObserveLastStand()
    {
        if (Prefs.DevMode && Find.WindowStack.WindowOfType<LastStandObserverWindow>() == null)
            Find.WindowStack.Add(new LastStandObserverWindow());
    }
}
