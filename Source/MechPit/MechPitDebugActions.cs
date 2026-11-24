using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechPit;

internal static class MechPitDebugActions
{
    [DebugAction("闪毁5-更多事件", "机械族袭击：强袭暴君",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnMechPitRaid()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail("GD5ME_MechTunnelRaid");
        if (incident?.Worker is not IncidentWorker_MechPitRaid worker)
        {
            Messages.Message("机械族袭击：强袭暴君测试失败：请确认已启用闪拓且事件定义已加载。",
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        // 直接执行事件，保留预警和出怪流程，并避开可触发性的同刻缓存。
        if (!worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message("机械族袭击：强袭暴君测试失败：需要地面地图、可用通道位置、敌对机械族和有效编队，且地图上须无巨型机械族地下通道或预警点。",
                MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
