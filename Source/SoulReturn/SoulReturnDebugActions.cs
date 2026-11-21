using LudeonTK;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.SoulReturn;

internal static class SoulReturnDebugActions
{
    [DebugAction("闪毁5-更多事件", "魂归枯海", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void OfferSoulReturn()
    {
        if (!Prefs.DevMode)
            return;

        string failure = SoulReturnOffers.TryOfferForDebug(Find.CurrentMap);
        if (failure != null)
            Messages.Message($"魂归枯海测试失败：{failure}", MessageTypeDefOf.RejectInput, historical: false);
    }
}
