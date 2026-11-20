using System.Linq;
using GD3;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.MechClusterQuests;

internal static class ClusterAftermathUtility
{
    internal const int PointsPerCluster = 10000;
    internal static float ClusterRate => GDSettings.threatRate * 0.01f;

    internal static int NewDueTick() => Find.TickManager.TicksGame +
        Rand.RangeInclusive(2 * GenDate.TicksPerDay, 5 * GenDate.TicksPerDay);

    internal static string TryIssueQuest(Map map, QuestScriptDef questDef, WorldObjectDef siteDef, float factor, bool debug)
    {
        if (map == null || map.Disposed || map.Parent is not Settlement || map.ParentFaction != Faction.OfPlayer)
            return "当前地图不是玩家定居点。";
        if (Faction.OfMechanoids is not { deactivated: false } || GDSettings.threatRate <= 0)
            return "缺少可用的机械巢派系或机械族集群倍率。";
        if (debug && Find.WorldObjects.Sites.OfType<MechClusterQuestSite>().Any(s =>
                s.def == siteDef && s.Origin == map.Parent && s.EffectSource != null))
            return "该定居点已有关联的后续任务。";

        // 按原版问题建筑的实际作用半径选址，确保效果能覆盖这一次过境的定居点。
        var candidates = DefDatabase<SitePartDef>.AllDefsListForReading.Where(p =>
            p.tags?.Contains("QuestConditionCauser") == true && p.Worker is SitePartWorker_ConditionCauser &&
            p.Worker.IsAvailable() && p.Worker.FactionCanOwn(Faction.OfMechanoids) &&
            p.conditionCauserDef?.GetCompProperties<CompProperties_CausesGameCondition>()?.worldRange > 0).InRandomOrder();
        foreach (SitePartDef part in candidates)
        {
            int range = part.conditionCauserDef.GetCompProperties<CompProperties_CausesGameCondition>().worldRange;
            if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, map.Tile, 1, Mathf.Min(10, range),
                    selectLandmarkChance: 0f, canBeSpace: map.Tile.LayerDef.isSpace, layer: map.Tile.Layer,
                    validator: t => t != map.Tile && t.Layer == map.Tile.Layer &&
                        !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldGrid.ApproxDistanceInTiles(t, map.Tile) < range))
                continue;

            int budget = Mathf.Max(1, Mathf.CeilToInt(StorytellerUtility.DefaultThreatPointsNow(map) * factor * ClusterRate));
            Slate slate = new();
            slate.Set("map", map);
            slate.Set("siteTile", tile);
            slate.Set("devicePart", part);
            slate.Set("points", (float)budget);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
            if (quest?.State != QuestState.Ongoing)
                return "后续任务未能启动。";
            QuestUtility.SendLetterQuestAvailable(quest);
            return null;
        }
        return "定居点周围没有能覆盖此地的可用任务地点。";
    }

    internal static bool TestRun(Slate slate) =>
        slate.Get<Map>("map") != null && slate.Get<SitePartDef>("devicePart") != null;

    internal static void CreateSite(string siteName)
    {
        Slate slate = QuestGen.slate;
        Quest quest = QuestGen.quest;
        SitePartDef part = slate.Get<SitePartDef>("devicePart");
        PlanetTile tile = slate.Get<PlanetTile>("siteTile");
        float budget = slate.Get<float>("points");
        var site = (MechClusterQuestSite)SiteMaker.MakeSite(part, tile, Faction.OfMechanoids, threatPoints: budget,
            worldObjectDef: DefDatabase<WorldObjectDef>.GetNamed(siteName));
        site.Initialize(slate.Get<Map>("map").Parent, Mathf.CeilToInt(budget));
        slate.Set("site", site);
        slate.Set("deviceLabel", part.conditionCauserDef.LabelCap.ToString());
        slate.Set("clusterCount", site.Clusters.Count);
        quest.SpawnWorldObject(site);
        quest.End(QuestEndOutcome.Success, inSignal: "site.LastDeviceDestroyed", sendStandardLetter: true, playSound: true);
        quest.End(QuestEndOutcome.Fail, inSignal: "site.Destroyed", sendStandardLetter: true);
    }
}
