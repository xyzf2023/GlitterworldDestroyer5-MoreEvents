using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace xyzf.GD5ME.BlackMechShelter;

internal static class BlackMechShelterDebugActions
{
    [DebugAction("闪毁5-更多事件", "庇护黑衣机械体", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void OfferBlackMechShelter()
    {
        if (!Prefs.DevMode)
        {
            return;
        }

        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestNode_Root_BlackMechShelter.DefName);
        Map map = Find.CurrentMap;
        string failure = def?.root is QuestNode_Root_BlackMechShelter
            ? QuestNode_Root_BlackMechShelter.GetDebugFailure(map)
            : "庇护任务定义未加载或根节点配置错误。";
        if (failure == null)
        {
            Slate slate = new();
            slate.Set(QuestNode_Root_BlackMechShelter.DebugMapKey, map);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            if (quest?.State == QuestState.NotYetAccepted && !quest.hidden)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
                return;
            }

            failure = "未能生成待接取的庇护任务。";
        }

        Messages.Message($"庇护黑衣机械体测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
