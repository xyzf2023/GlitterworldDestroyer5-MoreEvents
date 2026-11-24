using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace xyzf.GD5ME.LastStand;

public sealed class QuestNode_Root_LastStand : QuestNode
{
    internal const string DefName = "GD5ME_LastStand";
    private const string SiteDefName = "GD5ME_LastStandSite";
    private const string SitePartDefName = "GD5ME_LastStandEncounter";
    private const string DebugMapKey = "debugLastStandMap";
    private const string DebugTileKey = "debugLastStandTile";
    private const int CooperationScriptId = 300;

    protected override bool TestRunInt(Slate slate)
    {
        bool debug = TryGetDebugMap(slate, out Map map);
        return GetOfferFailure(debug, map, slate, out _, out _, out _) == null;
    }

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        bool debug = TryGetDebugMap(slate, out Map map);
        // 原版会在同一游戏刻复用资格检查结果，任务生成时复核实际状态和地点。
        if (GetOfferFailure(debug, map, slate, out PlanetTile tile, out WorldObjectDef siteDef,
                out SitePartDef sitePartDef) != null)
        {
            Invalidate(quest);
            return;
        }

        LastStandQuestPart part = new()
        {
            startedAt = Find.TickManager.TicksGame,
            seed = Rand.Int,
            realtime = MoreEventsMod.UseRealtimeLastStand,
            recordOfferForCooldown = !debug,
            inSignalEnable = slate.Get<string>("inSignal"),
            timeoutSignal = QuestGen.GenerateNewSignal("LastStandTimeout"),
            bothSurvivedSignal = QuestGen.GenerateNewSignal("LastStandBothSurvived"),
            oneSurvivedSignal = QuestGen.GenerateNewSignal("LastStandOneSurvived"),
            allLostSignal = QuestGen.GenerateNewSignal("LastStandAllLost"),
            hostileSignal = QuestGen.GenerateNewSignal("LastStandHostile")
        };
        if (!part.PrepareRosters())
        {
            Invalidate(quest);
            return;
        }

        var site = (LastStandSite)SiteMaker.MakeSite(sitePartDef, tile, faction: null, threatPoints: 0f,
            worldObjectDef: siteDef);
        part.site = site;
        site.Encounter = part;
        slate.Set("site", site);
        Faction hive = Faction.OfMechanoids;
        slate.Set("enemyFaction", hive);
        quest.SpawnWorldObject(site);
        quest.AddPart(part);

        if (part.Realtime)
        {
            quest.Letter(LetterDefOf.NegativeEvent, inSignal: part.BeforeArrivalLostSignal,
                label: "[beforeArrivalLostLabel]", text: "[beforeArrivalLostText]");
            quest.Letter(LetterDefOf.NeutralEvent, inSignal: part.SelfRetreatBothSignal,
                label: "[selfRetreatLabel]", text: "[selfRetreatBothText]");
            quest.Letter(LetterDefOf.NeutralEvent, inSignal: part.SelfRetreatScytherSignal,
                label: "[selfRetreatLabel]", text: "[selfRetreatScytherText]");
            quest.Letter(LetterDefOf.NeutralEvent, inSignal: part.SelfRetreatLancerSignal,
                label: "[selfRetreatLabel]", text: "[selfRetreatLancerText]");
        }

        quest.Letter(LetterDefOf.ThreatBig, inSignal: part.RaidArrivedSignal, relatedFaction: hive,
            label: "[raidLetterLabel]", text: "[raidLetterText]");
        quest.Letter(LetterDefOf.ThreatBig, inSignal: part.FinalRaidArrivedSignal, relatedFaction: hive,
            label: "[raidLetterLabel]", text: "[finalRaidLetterText]");
        quest.Letter(LetterDefOf.Death, inSignal: part.DefenderDiedSignal,
            label: "[deathLetterLabel]", text: "[deathLetterText]");
        quest.Letter(LetterDefOf.NegativeEvent, inSignal: part.timeoutSignal,
            label: "[timeoutLetterLabel]", text: "[timeoutLetterText]");
        quest.Letter(LetterDefOf.PositiveEvent, inSignal: part.bothSurvivedSignal,
            label: "[bothSurvivedLetterLabel]", text: "[bothSurvivedLetterText]");
        quest.Letter(LetterDefOf.PositiveEvent, inSignal: part.oneSurvivedSignal,
            label: "[oneSurvivedLetterLabel]", text: "[oneSurvivedLetterText]");
        quest.Letter(LetterDefOf.NegativeEvent, inSignal: part.allLostSignal,
            label: "[allLostLetterLabel]", text: "[allLostLetterText]");
        quest.Letter(LetterDefOf.NegativeEvent, inSignal: part.hostileSignal,
            label: "[hostileLetterLabel]", text: "[hostileLetterText]");
    }

    internal static string TryIssueForDebug(Map map)
    {
        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(DefName);
        if (def?.root is not QuestNode_Root_LastStand)
            return "任务定义未加载或根节点配置错误。";

        string failure = GetOfferFailure(debug: true, map, null, out PlanetTile tile, out _, out _);
        if (failure != null)
            return failure;

        Slate slate = new();
        slate.Set(DebugMapKey, map);
        slate.Set(DebugTileKey, tile);
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.State != QuestState.Ongoing || quest.hidden)
            return "未能启动背水一战。";

        QuestUtility.SendLetterQuestAvailable(quest);
        return null;
    }

    private static bool TryGetDebugMap(Slate slate, out Map map)
    {
        map = null;
        return Prefs.DevMode && slate.TryGet(DebugMapKey, out map);
    }

    private static string GetOfferFailure(bool debug, Map debugMap, Slate slate, out PlanetTile tile,
        out WorldObjectDef siteDef, out SitePartDef sitePartDef)
    {
        tile = PlanetTile.Invalid;
        siteDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail(SiteDefName);
        sitePartDef = DefDatabase<SitePartDef>.GetNamedSilentFail(SitePartDefName);
        if (!debug)
        {
            if (!MoreEventsMod.IsEventEnabled(DefName))
                return "背水一战已在模组设置中关闭。";
            if (!MoreEventsMod.MeetsEarliestDay(DefName))
                return "尚未达到背水一战的最早触发天数。";
        }

        if (siteDef?.worldObjectClass != typeof(LastStandSite) || sitePartDef == null)
            return "任务地点定义未正确加载。";

        List<Quest> activeQuests = Find.QuestManager.ActiveQuestsListForReading;
        for (int i = 0; i < activeQuests.Count; i++)
        {
            if (activeQuests[i].root?.defName == DefName)
                return "世界中已有背水一战任务。";
        }

        if (Faction.OfMechanoids is not { deactivated: false } hive || !hive.HostileTo(Faction.OfPlayer))
            return "需要已加载且与玩家敌对的机械巢派系。";

        if (!LastStandBattlefield.CanDeploy || !LastStandForces.CanGenerate(hive))
            return "缺少可用的黑衣机械族派系或战场所需的定义。";

        if (!debug)
        {
            if (Find.World.GetComponent<MissionComponent>()?.script_Finished?.Contains(CooperationScriptId) != true)
                return "尚未开启黑衣机械族贸易。";

            if (Find.World.GetComponent<LastStandQuestCooldown>().IsLastStandCoolingDown)
                return "背水一战仍在冷却。";
        }

        if (debug && (!IsGroundColony(debugMap) || !Find.Maps.Contains(debugMap)))
            return "需要已加载的玩家地面殖民地。";

        if (debug && slate != null && slate.TryGet(DebugTileKey, out PlanetTile preset) && preset.Valid &&
            !Find.WorldObjects.AnyWorldObjectAt(preset))
        {
            tile = preset;
            return null;
        }

        IEnumerable<Map> colonies = debug ? Gen.YieldSingle(debugMap) : Find.Maps.Where(map =>
            IsGroundColony(map) && MoreEventsMod.MeetsWealthThreshold(DefName, map));

        return LastStandSiteSelection.TryFind(colonies, out tile) ? null : "没有可用的地面殖民地或可达的任务地点。";
    }

    private static bool IsGroundColony(Map map) =>
        map != null && !map.Disposed && map.IsPlayerHome &&
        map.Parent is Settlement { Spawned: true } settlement && settlement.Faction == Faction.OfPlayer &&
        map.Tile.Valid && !map.Tile.LayerDef.isSpace && !Find.World.Impassable(map.Tile);

    private static void Invalidate(Quest quest)
    {
        quest.hidden = true;
        quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
    }
}
