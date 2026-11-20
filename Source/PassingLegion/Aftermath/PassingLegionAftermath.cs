using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.PassingLegion;

public sealed class PassingLegionAftermath : MapComponent
{
    internal const string QuestName = "GD5ME_PassingLegionProblemCauser";
    internal const string SiteName = "GD5ME_LegionClusterSite";
    internal const int PointsPerCluster = 10000;
    private List<int> dueTicks = new();

    public PassingLegionAftermath(Map map) : base(map) { }

    internal void Schedule()
    {
        if (ModsConfig.RoyaltyActive)
            dueTicks.Add(Find.TickManager.TicksGame + Rand.RangeInclusive(2 * GenDate.TicksPerDay, 5 * GenDate.TicksPerDay));
    }

    public override void MapComponentTick()
    {
        for (int i = dueTicks.Count - 1; i >= 0; i--)
        {
            if (Find.TickManager.TicksGame < dueTicks[i])
                continue;
            dueTicks.RemoveAt(i);
            string failure = TryIssueQuest(map, debug: false);
            if (failure != null)
                Log.Warning($"[GD5ME] 守御军团后续任务未生成：{failure}");
        }
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref dueTicks, "passingLegionDueTicks", LookMode.Value);
        dueTicks ??= new List<int>();
    }

    internal static string TryIssueQuest(Map map, bool debug)
    {
        if (debug && !Prefs.DevMode)
            return "未启用开发者模式。";
        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestName);
        WorldObjectDef siteDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SiteName);
        if (!ModsConfig.RoyaltyActive || def?.root is not QuestNode_LegionProblemCauser || siteDef == null)
            return "需要启用闪拓与皇权，并加载后续任务定义。";
        if (map == null || map.Disposed || map.Parent is not Settlement || map.ParentFaction != Faction.OfPlayer)
            return "当前地图不是玩家定居点。";
        if (Faction.OfMechanoids is not { deactivated: false } || GDSettings.threatRate <= 0)
            return "缺少可用的机械巢派系或机械族集群倍率。";
        if (debug && Find.WorldObjects.Sites.OfType<LegionClusterSite>().Any(s => s.Origin == map.Parent && s.EffectSource != null))
            return "该定居点已有关联的守御军团后续任务。";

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

            int budget = Mathf.Max(1, Mathf.CeilToInt(StorytellerUtility.DefaultThreatPointsNow(map) * 3f * ClusterRate));
            Slate slate = new();
            slate.Set("map", map);
            slate.Set("siteTile", tile);
            slate.Set("devicePart", part);
            slate.Set("points", (float)budget);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            if (quest?.State != QuestState.Ongoing)
                return "后续任务未能启动。";
            QuestUtility.SendLetterQuestAvailable(quest);
            if (debug)
            {
                // 已有自然倒计时时，直接测试相当于提前发出这一份任务。
                var pending = map.GetComponent<PassingLegionAftermath>().dueTicks;
                if (pending.Count > 0)
                    pending.Remove(pending.Min());
            }
            return null;
        }
        return "定居点周围没有能覆盖此地的可用任务地点。";
    }

    internal static float ClusterRate => GDSettings.threatRate * 0.01f;
}

public sealed class QuestNode_LegionProblemCauser : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") != null && slate.Get<SitePartDef>("devicePart") != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Quest quest = QuestGen.quest;
        SitePartDef part = slate.Get<SitePartDef>("devicePart");
        PlanetTile tile = slate.Get<PlanetTile>("siteTile");
        float budget = slate.Get<float>("points");
        var site = (LegionClusterSite)SiteMaker.MakeSite(part, tile, Faction.OfMechanoids, threatPoints: budget,
            worldObjectDef: DefDatabase<WorldObjectDef>.GetNamed(PassingLegionAftermath.SiteName));
        site.Initialize(slate.Get<Map>("map").Parent, Mathf.CeilToInt(budget));
        slate.Set("site", site);
        slate.Set("deviceLabel", part.conditionCauserDef.LabelCap.ToString());
        slate.Set("clusterCount", site.Clusters.Count);
        quest.SpawnWorldObject(site);
        quest.End(QuestEndOutcome.Success, inSignal: "site.LastDeviceDestroyed", sendStandardLetter: true, playSound: true);
        quest.End(QuestEndOutcome.Fail, inSignal: "site.Destroyed", sendStandardLetter: true);
    }
}
