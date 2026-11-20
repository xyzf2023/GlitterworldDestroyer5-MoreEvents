using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using xyzf.GD5ME.MechClusterQuests;

namespace xyzf.GD5ME.ConstructionCrew;

public sealed class ConstructionCrewAftermath : MapComponent
{
    internal const string QuestName = "GD5ME_ConstructionCrewProblemCauser";
    internal const string SiteName = "GD5ME_ConstructionCrewClusterSite";
    private const float ThreatFactor = 1f;
    private List<int> dueTicks = new();

    public ConstructionCrewAftermath(Map map) : base(map) { }

    internal void Schedule()
    {
        if (ModsConfig.RoyaltyActive)
            dueTicks.Add(ClusterAftermathUtility.NewDueTick());
    }

    public override void MapComponentTick()
    {
        for (int i = dueTicks.Count - 1; i >= 0; i--)
        {
            if (Find.TickManager.TicksGame < dueTicks[i])
                continue;
            dueTicks.RemoveAt(i);
            string failure = TryIssueQuest(map);
            if (failure != null)
                Log.Warning($"[GD5ME] 建设队后续任务未生成：{failure}");
        }
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref dueTicks, "constructionCrewDueTicks", LookMode.Value);
        dueTicks ??= new List<int>();
    }

    private static string TryIssueQuest(Map map)
    {
        var questDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestName);
        var siteDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SiteName);
        if (!ModsConfig.RoyaltyActive || questDef?.root is not QuestNode_ConstructionCrewProblemCauser || siteDef == null)
            return "需要启用皇权并加载后续任务定义。";
        return ClusterAftermathUtility.TryIssueQuest(map, questDef, siteDef, ThreatFactor, debug: false);
    }
}

public sealed class QuestNode_ConstructionCrewProblemCauser : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ClusterAftermathUtility.TestRun(slate);

    protected override void RunInt() => ClusterAftermathUtility.CreateSite(ConstructionCrewAftermath.SiteName);
}
