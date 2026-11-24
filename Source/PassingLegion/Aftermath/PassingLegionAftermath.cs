using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using xyzf.GD5ME.MechClusterQuests;

namespace xyzf.GD5ME.PassingLegion;

public sealed class PassingLegionAftermath : MapComponent
{
    internal const string QuestName = "GD5ME_PassingLegionProblemCauser";
    internal const string SiteName = "GD5ME_LegionClusterSite";
    private List<int> dueTicks = new();

    public PassingLegionAftermath(Map map) : base(map) { }

    internal void Schedule()
    {
        if (ModsConfig.RoyaltyActive && MoreEventsMod.LegionAftermath.enabled)
            dueTicks.Add(ClusterAftermathUtility.NewDueTick());
    }

    public override void MapComponentTick()
    {
        if (dueTicks.Count == 0 || !GenTicks.IsTickInterval(60))
            return;
        if (!MoreEventsMod.LegionAftermath.enabled)
        {
            dueTicks.Clear();
            return;
        }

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
        var questDef = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestName);
        var siteDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SiteName);
        if (!ModsConfig.RoyaltyActive || questDef?.root is not QuestNode_LegionProblemCauser || siteDef == null)
            return "需要启用闪拓与皇权，并加载后续任务定义。";
        string failure = ClusterAftermathUtility.TryIssueQuest(map, questDef, siteDef, MoreEventsMod.LegionAftermath.strengthMultiplier, debug);
        if (failure == null && debug)
        {
            // 已有自然倒计时时，直接测试相当于提前发出这一份任务。
            var pending = map.GetComponent<PassingLegionAftermath>().dueTicks;
            if (pending.Count > 0)
                pending.Remove(pending.Min());
        }
        return failure;
    }
}

public sealed class QuestNode_LegionProblemCauser : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ClusterAftermathUtility.TestRun(slate);

    protected override void RunInt() => ClusterAftermathUtility.CreateSite(PassingLegionAftermath.SiteName);
}
