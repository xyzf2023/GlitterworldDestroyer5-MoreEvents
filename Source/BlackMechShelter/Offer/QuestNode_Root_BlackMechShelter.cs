using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using RimWorld.QuestGen;
using Verse;
using xyzf.GD5ME.LastStand;

namespace xyzf.GD5ME.BlackMechShelter;

public sealed class QuestNode_Root_BlackMechShelter : QuestNode
{
    internal const string DefName = "GD5ME_BlackMechShelter";
    internal const string DebugMapKey = "debugBlackMechShelterMap";

    private const int CooperationScriptId = 300;
    internal const int WealthPerTier = 500000;
    private static readonly int[] PersonaDataCounts = { 1, 2, 3, 5 };

    protected override bool TestRunInt(Slate slate)
    {
        bool debug = TryGetDebugMap(slate, out Map debugMap);
        return GetOfferFailure(debug, out _) == null
            && (debug ? GetMapFailure(debugMap, debug: true) == null : EligibleMaps().Any());
    }

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        bool debug = TryGetDebugMap(slate, out Map map);
        if (GetOfferFailure(debug, out Faction blackFaction) != null
            || (debug ? GetMapFailure(map, debug: true) != null : !EligibleMaps().TryRandomElement(out map)))
        {
            // 原版会在同一游戏刻复用资格检查结果，生成时仍须复核地图与重复任务。
            quest.hidden = true;
            quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            return;
        }

        // 追兵和奖励仍按每 50 万财富升档，低财富殖民地至少使用第一档。
        int tier = (int)(map.wealthWatcher.WealthTotal / WealthPerTier);
        tier = System.Math.Clamp(tier, 1, 4);
        float basePoints = StorytellerUtility.DefaultThreatPointsNow(map);
        quest.points = basePoints;

        PawnKindDef kind = Rand.Bool ? GDDefOf.Mech_BlackScyther : GDDefOf.Mech_BlackLancer;
        Pawn visitor = quest.GeneratePawn(new PawnGenerationRequest(kind, blackFaction,
            PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true));
        slate.Set("visitor", visitor);
        slate.Set("visitorName", visitor.LabelShort);
        slate.Set("map", map);
        slate.Set("mapParent", map.Parent);

        string successSignal = QuestGen.GenerateNewSignal("BlackMechShelterSuccess");
        string failSignal = QuestGen.GenerateNewSignal("BlackMechShelterFail");
        quest.AddPart(new ShelterQuestPart
        {
            visitor = visitor,
            mapParent = map.Parent,
            tier = tier,
            basePoints = basePoints,
            recordOfferForCooldown = !debug,
            waveMultipliers = MoreEventsMod.RaidStrength.CaptureShelterWaveMultipliers(),
            firstRaidDelay = Rand.RangeInclusive(5000, 15000),
            inSignalEnable = slate.Get<string>("inSignal"),
            successSignal = successSignal,
            failSignal = failSignal
        });

        AddReward(quest, map, blackFaction, tier, successSignal);
        quest.PlayOneShotOnCamera(SoundDefOf.Quest_Succeded, inSignal: successSignal);
        quest.Letter(LetterDefOf.PositiveEvent, inSignal: successSignal,
            label: "[successLetterLabel]", text: "[successLetterText]");
        quest.End(QuestEndOutcome.Success, inSignal: successSignal);
        quest.End(QuestEndOutcome.Fail, inSignal: failSignal, sendStandardLetter: true, playSound: true);
        quest.End(QuestEndOutcome.InvalidPreAcceptance, inSignal: "mapParent.MapRemoved",
            signalListenMode: QuestPart.SignalListenMode.NotYetAcceptedOnly);
    }

    internal static string GetDebugFailure(Map map)
    {
        return GetOfferFailure(debug: true, out _) ?? GetMapFailure(map, debug: true);
    }

    private static bool TryGetDebugMap(Slate slate, out Map map)
    {
        map = null;
        return Prefs.DevMode && slate.TryGet(DebugMapKey, out map);
    }

    private static string GetOfferFailure(bool debug, out Faction blackFaction)
    {
        blackFaction = null;
        if (!debug)
        {
            if (!MoreEventsMod.IsEventEnabled(DefName))
                return "庇护黑衣机械族已在模组设置中关闭。";
            if (!MoreEventsMod.MeetsEarliestDay(DefName))
                return "尚未达到庇护黑衣机械族的最早触发天数。";
            if (Find.World.GetComponent<LastStandQuestCooldown>().IsShelterCoolingDown)
                return "庇护黑衣机械族仍在冷却。";
        }

        blackFaction = GDDefOf.BlackMechanoid == null ? null : GDUtility.BlackMechanoid;
        if (blackFaction == null || blackFaction.deactivated || blackFaction.HostileTo(Faction.OfPlayer))
        {
            return "需要已加载且与玩家非敌对的黑衣机械族派系。";
        }

        if (GDDefOf.Mech_BlackScyther == null || GDDefOf.Mech_BlackLancer == null
            || GDDefOf.BlackPersonaData == null || ThingSetMakerDefOf.Reward_ItemsStandard?.root == null)
        {
            return "缺少庇护任务所需的访客或奖励定义。";
        }

        if (!debug && Find.World.GetComponent<MissionComponent>()?.script_Finished?.Contains(CooperationScriptId) != true)
        {
            return "尚未开启黑衣机械族贸易。";
        }

        return null;
    }

    private static IEnumerable<Map> EligibleMaps()
    {
        return Find.Maps.Where(map => GetMapFailure(map, debug: false) == null);
    }

    private static string GetMapFailure(Map map, bool debug)
    {
        if (map == null || map.Disposed || map.Parent == null || !Find.Maps.Contains(map) || !map.IsPlayerHome)
        {
            return "需要已加载的玩家殖民地地图。";
        }

        if (!debug && !MoreEventsMod.MeetsWealthThreshold(DefName, map))
        {
            return "目标殖民地未达到庇护任务的财富门槛。";
        }

        if (Find.QuestManager.ActiveQuestsListForReading.Any(quest => !quest.Historical
            && quest.GetFirstPartOfType<ShelterQuestPart>()?.mapParent == map.Parent))
        {
            return "此殖民地已有待接取或正在进行的庇护任务。";
        }

        if (!ShelterRaids.CanUseMap(map) || map.Tile.LayerDef.isSpace
            || (IncidentDefOf.RaidEnemy.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
        {
            return "当前殖民地无法接收机械巢袭击。";
        }

        // 查验入口时保留随机状态，让任务池的资格检查不改变其他任务的抽选结果。
        Rand.PushState();
        try
        {
            return ShelterQuestPart.TryFindEntry(map, out _) ? null : "当前殖民地没有可用的访客入口。";
        }
        finally
        {
            Rand.PopState();
        }
    }

    private static void AddReward(Quest quest, Map map, Faction faction, int tier, string successSignal)
    {
        // 采用原版普通物品的预算浮动，人格数据按档位另行追加。
        float budget = 2000f * tier;
        List<Thing> items = ThingSetMakerDefOf.Reward_ItemsStandard.root.Generate(new ThingSetMakerParams
        {
            totalMarketValueRange = new FloatRange(0.7f, 1.3f) * budget,
            makingFaction = faction,
            validator = def => def != GDDefOf.BlackPersonaData
        });
        Thing personaData = ThingMaker.MakeThing(GDDefOf.BlackPersonaData);
        personaData.stackCount = PersonaDataCounts[tier - 1];
        items.Add(personaData);

        Reward_Items reward = new() { items = items };
        QuestPart_Choice.Choice choice = new();
        choice.rewards.Add(reward);
        quest.RewardChoice(Gen.YieldSingle(choice), successSignal);
        choice.questParts.Add(quest.DropPods(map.Parent, items, useTradeDropSpot: true, inSignal: successSignal));
    }
}
