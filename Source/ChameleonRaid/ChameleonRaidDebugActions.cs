using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonRaidDebugActions
{
    [DebugAction("闪毁5-更多事件", "袭击：幻铸魔君",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnChameleonRaid() => TrySpawnRaid(ChameleonRaidDefOf.GD5ME_ChameleonRaid,
        "幻铸魔君", "请检查敌对机械族、伪装定义和可步行进入地图的边缘位置。");

    [DebugAction("闪毁5-更多事件", "袭击：全员伪装",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnAllDisguisedRaid() => TrySpawnRaid(ChameleonRaidDefOf.GD5ME_AllDisguisedRaid,
        "全员伪装", "请检查敌对机械族、伪装外观和可用的集中入场位置。");

    private static void TrySpawnRaid(IncidentDef incident, string name, string failureReason)
    {
        if (incident?.Worker is not IncidentWorker_ChameleonRaidBase worker)
        {
            Messages.Message($"{name}袭击测试失败：请确认已启用闪融且事件定义已加载。",
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (!worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message($"{name}袭击测试失败：{failureReason}", MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
