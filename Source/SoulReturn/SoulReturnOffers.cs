using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using xyzf.GD5ME.LastStand;
using xyzf.GD5ME.QuestOffers;

namespace xyzf.GD5ME.SoulReturn;

public sealed class SoulReturnOffers : WorldComponent
{
    private const int CooperationScriptId = 300;
    private const int MinDelayTicks = 3 * GenDate.TicksPerHour;
    private const int MaxDelayTicks = 6 * GenDate.TicksPerHour;

    private int lastOfferTick = -1;
    private Dictionary<int, int> pendingByMapId = new();

    public SoulReturnOffers(World world) : base(world) { }

    internal static void NotifyBlackMechDeath(Map map)
    {
        const string defName = QuestNode_Root_SoulReturn.DefName;
        if (MoreEventsMod.IsEventEnabled(defName) && MoreEventsMod.MeetsEarliestDay(defName)
            && IsColony(map) && Find.Maps.Contains(map) && MoreEventsMod.MeetsWealthThreshold(defName, map))
            Find.World.GetComponent<SoulReturnOffers>()?.Schedule(map);
    }

    internal static void TryOfferAfterLastStand(Map map)
    {
        const string defName = QuestNode_Root_SoulReturn.DefName;
        if (!MoreEventsMod.IsEventEnabled(defName) || !MoreEventsMod.MeetsEarliestDay(defName)
            || map?.Parent is not LastStandSite)
            return;

        // 战场是临时地图，财富门槛按已加载的玩家殖民地判断。
        if (MoreEventsMod.GetWealthThreshold(defName) > 0 &&
            !Find.Maps.Any(colony => IsColony(colony) && MoreEventsMod.MeetsWealthThreshold(defName, colony)))
            return;

        Find.World.GetComponent<SoulReturnOffers>()?.TryOffer(map, debug: false);
    }

    internal static string TryOfferForDebug(Map map)
    {
        if (Find.World?.GetComponent<SoulReturnOffers>() is not { } offers)
            return "魂归枯海组件未加载。";

        return offers.TryOffer(map, debug: true);
    }

    private void Schedule(Map map)
    {
        if (pendingByMapId.ContainsKey(map.uniqueID) || GetOfferFailure(debug: false, out _) != null)
            return;

        pendingByMapId.Add(map.uniqueID, Find.TickManager.TicksGame + Rand.RangeInclusive(MinDelayTicks, MaxDelayTicks));
    }

    public override void WorldComponentTick()
    {
        if (pendingByMapId.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        int dueMapId = -1;
        int earliestTick = int.MaxValue;
        foreach (var (mapId, dueTick) in pendingByMapId)
        {
            if (dueTick <= now && dueTick < earliestTick)
            {
                dueMapId = mapId;
                earliestTick = dueTick;
            }
        }

        if (dueMapId < 0)
            return;

        // 事件开关、天数和财富在登记预约时检查。到期只尝试一次，地图卸载或任务条件变化时丢弃。
        pendingByMapId.Remove(dueMapId);
        Map map = Find.Maps.Find(candidate => candidate.uniqueID == dueMapId);
        if (IsColony(map))
            TryOffer(map, debug: false);
    }

    private string TryOffer(Map map, bool debug)
    {
        if (map is not { Disposed: false, Parent: not null } || !Find.Maps.Contains(map))
            return "需要已加载的目标地图。";

        string failure = GetOfferFailure(debug, out QuestScriptDef def);
        if (failure != null)
            return failure;

        List<Corpse> corpses = SoulReturnQuestPart.CollectCorpses(map);
        Slate slate = new();
        slate.Set(QuestNode_Root_SoulReturn.MapKey, map);
        slate.Set(QuestNode_Root_SoulReturn.CorpseKey, corpses.FirstOrDefault());
        slate.Set("soulReturnCorpseCount", corpses.Count);
        // 直接检查当前地图，避免原版任务可用性缓存跨地图复用检查结果。
        if (!def.root.TestRun(slate))
            return "缺少合格遗骸、任务所需定义或有效的任务地点。";

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.State != QuestState.NotYetAccepted || quest.hidden)
            return "未能生成待接取的魂归枯海任务。";

        if (!debug)
        {
            lastOfferTick = Find.TickManager.TicksGame;
            pendingByMapId.Clear();
        }

        QuestUtility.SendLetterQuestAvailable(quest);
        return null;
    }

    private string GetOfferFailure(bool debug, out QuestScriptDef def)
    {
        def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestNode_Root_SoulReturn.DefName);
        if (def?.root is not QuestNode_Root_SoulReturn)
            return "任务定义未加载或根节点配置错误。";

        Faction faction = GDDefOf.BlackMechanoid == null ? null : GDUtility.BlackMechanoid;
        if (faction is not { deactivated: false } || faction.HostileTo(Faction.OfPlayer))
            return "需要已加载且与玩家非敌对的黑衣机械族派系。";

        foreach (Quest quest in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (quest?.root == def && !quest.Historical)
                return "世界中已有待接取或正在进行的魂归枯海任务。";
        }

        if (!debug)
        {
            if (QuestOfferCooldown.IsActive(def.defName, lastOfferTick))
                return "魂归枯海仍在冷却。";

            if (world.GetComponent<MissionComponent>()?.script_Finished?.Contains(CooperationScriptId) != true)
                return "尚未开启黑衣机械族贸易。";
        }

        return null;
    }

    private static bool IsColony(Map map) =>
        map is { Disposed: false, Parent: not null and not LastStandSite, IsPlayerHome: true };

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lastOfferTick, "lastOfferTick", -1);
        Scribe_Collections.Look(ref pendingByMapId, "pendingByMapId", LookMode.Value, LookMode.Value);
        pendingByMapId ??= new();
    }
}
