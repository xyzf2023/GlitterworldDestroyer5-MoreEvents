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
    private List<PendingQuest> pendingQuests = new();

    public ConstructionCrewAftermath(Map map) : base(map) { }

    internal bool TrySchedule()
    {
        if (!ModsConfig.RoyaltyActive || !MoreEventsMod.CrewAftermath.enabled)
            return false;
        pendingQuests.Add(new PendingQuest { dueTick = ClusterAftermathUtility.NewDueTick() });
        return true;
    }

    public override void MapComponentTick()
    {
        if (pendingQuests.Count == 0 || !GenTicks.IsTickInterval(60))
            return;
        if (!MoreEventsMod.CrewAftermath.enabled)
        {
            pendingQuests.Clear();
            return;
        }

        for (int i = pendingQuests.Count - 1; i >= 0; i--)
        {
            if (Find.TickManager.TicksGame < pendingQuests[i].dueTick)
                continue;
            pendingQuests.RemoveAt(i);
            string failure = TryIssueQuest(map);
            if (failure != null)
                Log.Warning($"[GD5ME] 建设队后续任务未生成：{failure}");
        }
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref pendingQuests, "constructionCrewPendingQuests", LookMode.Deep);
        if (Scribe.mode != LoadSaveMode.LoadingVars || pendingQuests != null)
            return;

        // 旧版只保存到期刻，读取后保留原来的预约时间。
        List<int> oldDueTicks = null;
        Scribe_Collections.Look(ref oldDueTicks, "constructionCrewDueTicks", LookMode.Value);
        pendingQuests = new();
        if (oldDueTicks != null)
            foreach (int dueTick in oldDueTicks)
                pendingQuests.Add(new PendingQuest { dueTick = dueTick });
    }

    private static string TryIssueQuest(Map map)
    {
        var questDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestName);
        var siteDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SiteName);
        if (!ModsConfig.RoyaltyActive || questDef?.root is not QuestNode_ConstructionCrewProblemCauser || siteDef == null)
            return "需要启用皇权并加载后续任务定义。";
        return ClusterAftermathUtility.TryIssueQuest(map, questDef, siteDef, MoreEventsMod.CrewAftermath.strengthMultiplier, debug: false);
    }

    private sealed class PendingQuest : IExposable
    {
        internal int dueTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref dueTick, nameof(dueTick));
        }
    }
}

public sealed class QuestNode_ConstructionCrewProblemCauser : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ClusterAftermathUtility.TestRun(slate);

    protected override void RunInt() => ClusterAftermathUtility.CreateSite(ConstructionCrewAftermath.SiteName);
}
