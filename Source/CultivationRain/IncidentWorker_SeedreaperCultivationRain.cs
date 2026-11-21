using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.CultivationRain;

public sealed class IncidentWorker_SeedreaperCultivationRain : IncidentWorker_MakeGameCondition
{
    private const string CombatRainDefName = "MF_SeedreaperCombatRainCondition";

    private sealed class DebugIncidentParms : IncidentParms
    {
        internal string FailureReason;
    }

    internal string ExecuteDebug(Map map)
    {
        DebugIncidentParms parms = new() { target = map, forced = true };
        return TryExecute(parms) ? null : parms.FailureReason;
    }

    protected override bool CanFireNowSub(IncidentParms parms) => GetBlockReason(parms) == null;

    private string GetBlockReason(IncidentParms parms)
    {
        if (parms.target is not Map { Disposed: false } map)
            return "当前地图无效。";

        GameConditionDef combatRain = DefDatabase<GameConditionDef>.GetNamedSilentFail(CombatRainDefName);
        if (def.gameCondition?.weatherDef == null || combatRain == null)
            return "未加载闪融的天鲲降雨定义。";

        if (map.gameConditionManager.ConditionIsActive(combatRain))
            return "地图上已有战术暴雨。";

        return base.CanFireNowSub(parms) ? null : "谱育播雨已生效，或与当前地图状态冲突。";
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        string failure = GetBlockReason(parms);
        if (failure != null)
        {
            if (parms is DebugIncidentParms debug)
                debug.FailureReason = failure;
            return false;
        }

        Map map = (Map)parms.target;
        int duration = Mathf.RoundToInt(def.durationDays.RandomInRange * GenDate.TicksPerDay);
        // 直接创建闪融的地图状态，来源天鲲和定向催生植物均留空。
        GameCondition rain = GameConditionMaker.MakeCondition(def.gameCondition, duration);
        rain.forceDisplayAsDuration = true;
        map.gameConditionManager.RegisterCondition(rain);
        SendStandardLetter(parms, new TargetInfo(map.Center, map));
        return true;
    }
}
