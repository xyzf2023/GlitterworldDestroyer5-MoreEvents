using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

internal static class CrashedClusterDebugActions
{
    [DebugAction("闪毁5-更多事件", "坠毁的机械集群", requiresRoyalty: true,
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnCrashedCluster()
    {
        if (CrashedClusterDefOf.GD5ME_FailedMechClusterLanding?.Worker is not IncidentWorker_CrashedMechCluster worker
            || !worker.TryExecuteDebug(Find.CurrentMap))
        {
            Messages.Message("坠毁的机械集群测试失败：请确认当前为地面地图，且机械族派系和落点可用。若已有集群正在坠落，请等待其着地。",
                MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
