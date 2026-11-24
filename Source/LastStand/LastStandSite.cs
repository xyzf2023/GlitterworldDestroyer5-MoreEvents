using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

public sealed class LastStandSite : Site
{
    public LastStandQuestPart Encounter;
    private Pawn remainingScyther, remainingLancer;
    private bool closeUnvisited;
    private LastStandEnvironmentState cachedEnvState;
    internal bool PauseAfterGravshipLanding;
    internal float BackgroundTemperature;
    internal bool BackgroundActive => closeUnvisited || Encounter is { Realtime: true, PlayerArrived: false };
    internal bool RealtimeBattlefield => closeUnvisited || Encounter is { Realtime: true };
    internal bool HasSuspendedTicks => cachedEnvState is { TicksSuspended: true };

    internal LastStandEnvironmentState GetEnvironmentState(Map map)
    {
        if (cachedEnvState == null || cachedEnvState.map != map)
            cachedEnvState = map.GetComponent<LastStandEnvironmentState>();
        return cachedEnvState;
    }

    // 原版定居操作会替换整个任务地点。
    public override AcceptanceReport CanBeSettled => Encounter == null ? base.CanBeSettled : false;

    internal bool BlocksCaravanReform
    {
        get
        {
            Map map = Map;
            return Encounter?.HasLivingBlackDefenders(map) == true ||
                LastStandQuestPart.IsLivingBlackDefenderHere(remainingScyther, map) ||
                LastStandQuestPart.IsLivingBlackDefenderHere(remainingLancer, map);
        }
    }

    internal void FinishEncounter(Pawn scyther, Pawn lancer, bool closeBackground)
    {
        // 提前结算时，地点继续追踪仍在地图上的任务机体。
        Map map = Map;
        closeUnvisited = closeBackground;
        bool keepMap = !CanRemoveUnvisitedBattlefield(map);
        remainingScyther = keepMap && LastStandQuestPart.IsLivingBlackDefenderHere(scyther, map) ? scyther : null;
        remainingLancer = keepMap && LastStandQuestPart.IsLivingBlackDefenderHere(lancer, map) ? lancer : null;
        Encounter = null;
        LastStandEnvironment.SyncSite(this);
    }

    internal void ResumeBattlefield(Map map)
    {
        LastStandEnvironment.End(map);
        Find.ColonistBar.MarkColonistsDirty();
        GetComponent<FormCaravanComp>()?.CompTickInterval(0);
    }

    internal bool KeepUnvisitedBattlefieldForLanding(Map map)
    {
        if (!closeUnvisited)
            return false;
        closeUnvisited = false;
        ResumeBattlefield(map);
        return true;
    }

    public override void PostAdd()
    {
        base.PostAdd();
        LastStandEnvironment.SyncSite(this);
    }

    public override void PostRemove()
    {
        base.PostRemove();
        cachedEnvState = null;
        LastStandEnvironment.SyncSite(this);
    }

    public override void Notify_MyMapRemoved(Map map)
    {
        base.Notify_MyMapRemoved(map);
        cachedEnvState = null;
        LastStandEnvironment.SyncSite(this);
    }

    internal void RemoveUnvisitedBattlefield()
    {
        if (!closeUnvisited || !Spawned || Destroyed)
            return;
        Map map = Map;
        if (!CanRemoveUnvisitedBattlefield(map))
            return;
        if (map is { Disposed: false })
            Current.Game.DeinitAndRemoveMap(map, notifyPlayer: false);
        if (!Destroyed)
            Destroy();
    }

    // 飞船进入落点确认的这一刻仍会运行任务刻，地图必须保留到确认或取消。
    private bool CanRemoveUnvisitedBattlefield(Map map) =>
        closeUnvisited && !LastStandPlayerArrival.IsGravshipLandingMap(map);

    public override void PostMapGenerate()
    {
        base.PostMapGenerate();
        // 商队和空降来访都会先生成地点地图，在交给玩家前一次性布置已到场的所有队伍。
        if (Encounter is { Realtime: false } normal)
            normal.EnterMap(Map);
        LastStandEnvironment.SyncSite(this);
    }

    // 未抵达时沿用未探索地点的到访选项；已有地图的精确着陆和查看按钮会提前暴露现场。
    public override IEnumerable<Gizmo> GetGizmos() => BackgroundActive ? Array.Empty<Gizmo>() : base.GetGizmos();

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan) =>
        BackgroundActive ? CaravanArrivalAction_VisitSite.GetFloatMenuOptions(caravan, this) : base.GetFloatMenuOptions(caravan);

    public override IEnumerable<FloatMenuOption> GetTransportersFloatMenuOptions(IEnumerable<IThingHolder> pods,
        Action<PlanetTile, TransportersArrivalAction> launchAction) => BackgroundActive
            ? TransportersArrivalAction_VisitSite.GetFloatMenuOptions(launchAction, pods, this)
            : base.GetTransportersFloatMenuOptions(pods, launchAction);

    public override IEnumerable<FloatMenuOption> GetShuttleFloatMenuOptions(IEnumerable<IThingHolder> pods,
        Action<PlanetTile, TransportersArrivalAction> launchAction) => BackgroundActive
            ? TransportersArrivalAction_VisitSite.GetFloatMenuOptions(launchAction, pods, this)
            : base.GetShuttleFloatMenuOptions(pods, launchAction);

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        Map map = Map;
        if (closeUnvisited)
        {
            alsoRemoveWorldObject = CanRemoveUnvisitedBattlefield(map);
            return alsoRemoveWorldObject;
        }
        // 最后一台阵亡与任务结算之间也保留地图，让伤害结束后的外交结果先确定。
        if (Encounter != null || PauseAfterGravshipLanding)
            return false;

        if (!LastStandQuestPart.IsLivingBlackDefenderHere(remainingScyther, map))
            remainingScyther = null;
        if (!LastStandQuestPart.IsLivingBlackDefenderHere(remainingLancer, map))
            remainingLancer = null;
        if (remainingScyther != null || remainingLancer != null ||
            map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count > 0 ||
            (GDUtility.BlackMechanoid is { } black && map.mapPawns.SpawnedPawnsInFaction(black).Count > 0))
            return false;

        // 原版继续保护飞船、运输舱以及其他阻止移除地图的对象。
        return base.ShouldRemoveMapNow(out alsoRemoveWorldObject);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref closeUnvisited, "closeUnvisited");
        Scribe_Values.Look(ref PauseAfterGravshipLanding, "pauseAfterGravshipLanding");
        Scribe_Values.Look(ref BackgroundTemperature, "backgroundTemperature");
        Scribe_References.Look(ref Encounter, "encounter");
        Scribe_References.Look(ref remainingScyther, "remainingScyther");
        Scribe_References.Look(ref remainingLancer, "remainingLancer");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            LastStandEnvironment.SyncSite(this);
    }
}
