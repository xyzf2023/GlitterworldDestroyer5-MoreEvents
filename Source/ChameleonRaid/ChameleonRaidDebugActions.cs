using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonRaidDebugActions
{
    [DebugAction("闪毁5-更多事件", "袭击：幻铸魔君",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnChameleonRaid()
    {
        if (ChameleonRaidDefOf.GD5ME_ChameleonRaid?.Worker is not IncidentWorker_ChameleonRaid worker)
        {
            Messages.Message("幻铸魔君袭击测试失败：请确认已启用闪融且事件定义已加载。",
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (!worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message("幻铸魔君袭击测试失败：请检查敌对机械族、伪装定义和可步行进入地图的边缘位置。",
                MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
