using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

internal static class MechBurrowDebugActions
{
    [DebugAction("闪毁5-更多事件", "机械族挖洞袭击",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnMechBurrowRaid()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail("GD5ME_MechBurrowRaid");
        if (incident?.Worker is not IncidentWorker_MechBurrowRaid worker)
        {
            Messages.Message("机械族挖洞袭击测试失败：事件定义未正确加载。",
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        // 每次点击只执行一次；直接走原版执行入口，避免开发参数污染可触发性缓存。
        if (!worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message("机械族挖洞袭击测试失败：请确认当前为有殖民者的地面家园地图、机械族可用，且至少存在两个合法洞口位置及所需编组。",
                MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
