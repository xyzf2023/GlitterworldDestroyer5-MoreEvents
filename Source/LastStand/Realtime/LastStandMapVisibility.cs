using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandMapVisibility
{
    static LastStandMapVisibility()
    {
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo Callback(string name) => typeof(LastStandMapVisibility).GetMethod(name, callbacks);
        HarmonyHelper.Patch(typeof(Game).GetProperty(nameof(Game.CurrentMap)).SetMethod, Callback(nameof(CanSelectMap)));
        HarmonyHelper.Patch(typeof(Storyteller).GetProperty(nameof(Storyteller.AllIncidentTargets)).GetMethod,
            postfix: Callback(nameof(FilterIncidentTargets)));
        HarmonyHelper.Patch(typeof(LetterStack).GetMethod(nameof(LetterStack.ReceiveLetter),
            [typeof(Letter), typeof(string), typeof(int), typeof(bool)]), Callback(nameof(CanShowLetter)));
        HarmonyHelper.Patch(typeof(Messages).GetMethod(nameof(Messages.Message), [typeof(Message), typeof(bool)]),
            Callback(nameof(CanShowMessage)));
    }

    private static bool Hidden(Map map) => LastStandEnvironment.IsBackgroundMap(map);
    private static bool CanSelectMap(Map value) => !LastStandEnvironment.HasActiveBackground || !Hidden(value) || LastStandPlayerArrival.IsGravshipLandingMap(value);

    private static void FilterIncidentTargets(List<IIncidentTarget> __result)
    {
        if (LastStandEnvironment.HasActiveBackground)
            __result.RemoveAll(static target => target is Map map && Hidden(map));
    }

    // 地点信件仍然可见；只隐藏能让玩家看到未到访地图内部的战斗通知。
    private static bool CanShowLetter(Letter let) => !LastStandEnvironment.HasActiveBackground || let == null || !OnlyHiddenCells(let.lookTargets);
    private static bool CanShowMessage(Message msg) => !LastStandEnvironment.HasActiveBackground || msg == null || !OnlyHiddenCells(msg.lookTargets);

    private static bool OnlyHiddenCells(LookTargets lookTargets)
    {
        if (lookTargets?.targets is not { Count: > 0 } targets)
            return false;
        foreach (GlobalTargetInfo target in targets)
            if (target.WorldObject != null || !Hidden(target.Map))
                return false;
        return true;
    }
}
