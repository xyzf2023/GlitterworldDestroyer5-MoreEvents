using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CropThief;

internal static class CropThiefDebugActions
{
    [DebugAction("闪毁5-更多事件", "偷菜的天鲲", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartCropThief()
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_CropThief.DefName);
        string failure = incident?.Worker is IncidentWorker_CropThief worker
            ? worker.ExecuteDebug(Find.CurrentMap)
            : "未加载闪融专属事件「偷菜的天鲲」。";
        if (failure != null)
            Messages.Message($"偷菜的天鲲测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
