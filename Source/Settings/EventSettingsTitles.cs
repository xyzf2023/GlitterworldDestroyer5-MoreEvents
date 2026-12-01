using RimWorld;
using Verse;
using xyzf.GD5ME.CropThief;

namespace xyzf.GD5ME.Settings;

internal static class EventSettingsTitles
{
    internal static string For(string id, out bool isQuest)
    {
        isQuest = false;
        if (id == EventWealthThresholds.HostileRefits)
            return MoreEventsMod.HostileMechRefitsAvailable ? "GD5ME_HostileMechRefitsUnlockedLabel".Translate().ToString() : null;

        if (DefDatabase<IncidentDef>.GetNamedSilentFail(id) is { } incident)
        {
            if (id == IncidentWorker_CropThief.DefName)
                return incident.LabelCap;

            // 原版袭击标题由策略和派系动态生成，此事件的揭示信又与单体伪装共用。
            return id == "GD5ME_AllDisguisedRaid"
                ? "GD5ME_AllDisguisedRaid_SettingsName".Translate().ToString()
                : incident.letterLabel;
        }

        QuestScriptDef quest = DefDatabase<QuestScriptDef>.GetNamedSilentFail(id);
        if (quest == null)
            return null;

        isQuest = true;
        // 庇护任务的名称包含实际访客，设置界面使用稳定的概括名称。
        if (id == "GD5ME_BlackMechShelter")
            return "GD5ME_BlackMechShelter_SettingsName".Translate();

        // 其余任务的名称规则为固定文本，直接读取当前语言的任务标题。
        return quest.questNameRules?.Rules.Find(rule => rule.keyword == "questName")?.Generate();
    }
}
