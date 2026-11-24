using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using xyzf.GD5ME.BlackMechShelter;
using xyzf.GD5ME.LastStand;
using xyzf.GD5ME.LostAssaultTyrant;
using xyzf.GD5ME.SoulReturn;

namespace xyzf.GD5ME.Settings;

[StaticConstructorOnStartup]
internal static class StorytellerIncidentSettings
{
    // 在首次应用玩家设置之前保留已加载的定义值，重置时也使用同一份默认值。
    private static readonly Dictionary<string, (IncidentDef def, float weight, float cooldown, bool useRoyaltyWeight)> Incidents =
        DefDatabase<IncidentDef>.AllDefsListForReading
            .Where(MoreEventsMod.OwnsIncident)
            .ToDictionary(def => def.defName, def =>
            {
                bool useRoyaltyWeight = ModsConfig.RoyaltyActive && def.baseChanceWithRoyalty >= 0f;
                return (def, useRoyaltyWeight ? def.baseChanceWithRoyalty : def.baseChance, def.minRefireDays, useRoyaltyWeight);
            });
    private static readonly Dictionary<string, (QuestScriptDef def, float weight)> Quests =
        DefDatabase<QuestScriptDef>.AllDefsListForReading
            .Where(def => def.defName is QuestNode_Root_BlackMechShelter.DefName or QuestNode_Root_LastStand.DefName)
            .ToDictionary(def => def.defName, def => (def, def.rootSelectionWeight));

    static StorytellerIncidentSettings() => Apply();

    internal static bool HasWeight(string id) => Incidents.ContainsKey(id) || Quests.ContainsKey(id);

    internal static float DefaultWeight(string id) => Incidents.TryGetValue(id, out var incident)
        ? incident.weight
        : Quests.TryGetValue(id, out var quest) ? quest.weight : 0f;

    internal static void ApplyWeight(string id, float weight)
    {
        if (Incidents.TryGetValue(id, out var incident))
        {
            if (incident.useRoyaltyWeight)
                incident.def.baseChanceWithRoyalty = weight;
            else
                incident.def.baseChance = weight;
        }
        else if (Quests.TryGetValue(id, out var quest))
            quest.def.rootSelectionWeight = weight;
    }

    internal static bool HasCooldown(string id) =>
        (id != IncidentWorker_LostAssaultTyrant.IncidentDefName && Incidents.ContainsKey(id)) ||
        id is QuestNode_Root_BlackMechShelter.DefName or QuestNode_Root_LastStand.DefName or QuestNode_Root_SoulReturn.DefName;

    internal static float DefaultCooldown(string id) => id switch
    {
        QuestNode_Root_LastStand.DefName => 60f,
        QuestNode_Root_SoulReturn.DefName => 30f,
        _ => Incidents.TryGetValue(id, out var entry) ? entry.cooldown : 0f
    };

    internal static void ApplyCooldown(string id, float days)
    {
        if (id != IncidentWorker_LostAssaultTyrant.IncidentDefName && Incidents.TryGetValue(id, out var entry))
            entry.def.minRefireDays = days;
    }

    internal static void Apply()
    {
        foreach (string id in Incidents.Keys)
        {
            ApplyWeight(id, MoreEventsMod.GetEventWeight(id));
            if (id != IncidentWorker_LostAssaultTyrant.IncidentDefName)
                ApplyCooldown(id, MoreEventsMod.GetCooldownDays(id));
        }
        foreach (string id in Quests.Keys)
            ApplyWeight(id, MoreEventsMod.GetEventWeight(id));
    }
}
