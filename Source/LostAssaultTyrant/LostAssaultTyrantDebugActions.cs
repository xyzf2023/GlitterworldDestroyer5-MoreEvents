using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

internal static class LostAssaultTyrantDebugActions
{
    private const string ExpansionPackageId = "qiuci.GD5.Expansion";

    [DebugAction("闪毁5-更多事件", "迷路的强袭暴君",
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartLostAssaultTyrant()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_LostAssaultTyrant.IncidentDefName);
        string failure;
        if (incident == null)
        {
            failure = ModsConfig.IsActive(ExpansionPackageId)
                ? $"未加载事件定义 {IncidentWorker_LostAssaultTyrant.IncidentDefName}。"
                : "未启用闪耀世界毁灭者5：拓展。";
        }
        else if (incident.workerClass != typeof(IncidentWorker_LostAssaultTyrant))
        {
            failure = "事件定义的执行类配置不正确。";
        }
        else
        {
            failure = ((IncidentWorker_LostAssaultTyrant)incident.Worker).ExecuteDebug(Find.CurrentMap);
        }

        if (failure != null)
        {
            Messages.Message($"迷路的强袭暴君测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
        }
    }
}
