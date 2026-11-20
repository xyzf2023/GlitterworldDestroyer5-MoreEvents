using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.MechClusterQuests;

public sealed class MechClusterQuestSite : Site
{
    private MapParent origin;
    private List<MechClusterQuestObjective> clusters = new();
    private Lord defenders;
    private Building activator;
    private bool awake;
    private bool activatorDestroyed;

    internal MapParent Origin => origin;
    internal List<MechClusterQuestObjective> Clusters => clusters;
    internal Thing EffectSource => parts[0].conditionCauser;
    internal bool Awake => awake;
    internal bool NeedsActivator => !activatorDestroyed;
    internal string WakeSignal => "GD5ME.MechClusterQuestWake." + ID;

    internal void Initialize(MapParent settlement, int total)
    {
        origin = settlement;
        while (total > 0)
        {
            int points = System.Math.Min(ClusterAftermathUtility.PointsPerCluster, total);
            clusters.Add(new MechClusterQuestObjective { points = points });
            total -= points;
        }
    }

    public override IEnumerable<GenStepWithParams> ExtraGenStepDefs
    {
        get
        {
            // 保留问题建筑地点的世界效果和图标，用集群替换其单独生成设备的小屋。
            foreach (GenStepWithParams step in base.ExtraGenStepDefs)
                if (step.def.genStep is not GenStep_ConditionCauser)
                    yield return step;
            yield return new GenStepWithParams(DefDatabase<GenStepDef>.GetNamed("GD5ME_MechClusterQuest"),
                new GenStepParams { sitePart = parts[0] });
        }
    }

    internal void RegisterDefenders(Lord group, Building sensor)
    {
        defenders = group;
        activator = sensor;
        if (sensor?.TryGetComp<CompSendSignalOnMotion>() is { } motion)
        {
            motion.signalTag = WakeSignal;
            if (awake)
                motion.Expire();
        }
    }

    internal void WakeDefenders()
    {
        if (defenders == null || awake)
            return;
        awake = true;
        activator?.TryGetComp<CompSendSignalOnMotion>()?.Expire();
        if (defenders.CurLordToil is LordToil_Sleep)
            defenders.Notify_DormancyWakeup();
    }

    internal void DeviceDestroyed(Building device)
    {
        MechClusterQuestObjective objective = clusters.Find(c => c.device == device);
        if (objective == null || objective.destroyed)
            return;
        objective.destroyed = true;
        objective.device = null;
        WakeDefenders();
        if (clusters.All(c => c.destroyed))
            FinishQuest();
    }

    internal void ForgetGeneratedGroup()
    {
        foreach (MechClusterQuestObjective cluster in clusters)
            cluster.device = null;
        defenders = null;
        activator = null;
    }

    private void FinishQuest()
    {
        Thing source = EffectSource;
        if (source == null)
            return;
        parts[0].conditionCauser = null;
        // 非叠加环境可能正由另一处地点维持，保留由其他来源共同续期的原版条件。
        var effect = source.TryGetComp<CompCauseGameCondition>();
        foreach (GameCondition condition in effect.CausedConditions.ToList())
        {
            if (condition.conditionCauser != source || condition.Expired)
                continue;
            Thing other = effect.Props.preventConditionStacking ? OtherSourceInRange(effect, condition) : null;
            if (other == null)
                condition.End();
            else
                condition.conditionCauser = other;
        }
        QuestUtility.SendQuestTargetSignals(questTags, "LastDeviceDestroyed", this.Named("SUBJECT"));
    }

    private static Thing OtherSourceInRange(CompCauseGameCondition effect, GameCondition condition)
    {
        Map affected = condition.gameConditionManager.ownerMap;
        if (affected == null)
            return null;
        foreach (Map map in Find.Maps)
            foreach (Thing device in map.listerThings.ThingsInGroup(ThingRequestGroup.ConditionCauser))
                if (Maintains(device))
                    return device;
        return Find.WorldObjects.Sites.SelectMany(s => s.parts).Select(p => p.conditionCauser).FirstOrDefault(Maintains);

        bool Maintains(Thing thing) => thing != null && !thing.Destroyed &&
            thing.TryGetComp<CompCauseGameCondition>() is { } other && other != effect &&
            other.ConditionDef == effect.ConditionDef && other.InAoE(affected.Tile) && other.CausedConditions.Contains(condition);
    }

    internal void ReceiveWakeSignal(Signal signal)
    {
        if (awake || defenders == null)
            return;
        if (signal.tag == WakeSignal ||
            (signal.tag == "CompCanBeDormant.WakeUp" && signal.args.TryGetArg("SUBJECT", out Thing thing) &&
             ((thing is Pawn pawn && pawn.GetLord() == defenders) ||
              (defenders.LordJob is LordJob_MechanoidDefendBase group && group.things.Contains(thing)))))
            WakeDefenders();
    }

    public override void Notify_MyMapAboutToBeRemoved()
    {
        if (defenders != null && defenders.CurLordToil is not LordToil_Sleep)
            awake = true;
        if (activator != null)
            activatorDestroyed = activator.Destroyed;
        foreach (MechClusterQuestObjective cluster in clusters)
        {
            if (cluster.device is { Destroyed: false } device)
                cluster.hitPoints = device.HitPoints;
            cluster.device = null;
        }
        defenders = null;
        activator = null;
        base.Notify_MyMapAboutToBeRemoved();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref origin, "legionOrigin");
        Scribe_Collections.Look(ref clusters, "legionClusters", LookMode.Deep);
        Scribe_References.Look(ref defenders, "legionDefenders");
        if (Scribe.mode == LoadSaveMode.Saving && activator?.Destroyed == true)
        {
            activatorDestroyed = true;
            activator = null;
        }
        Scribe_References.Look(ref activator, "legionActivator");
        Scribe_Values.Look(ref awake, "legionAwake");
        Scribe_Values.Look(ref activatorDestroyed, "legionActivatorDestroyed");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            foreach (MechClusterQuestObjective cluster in clusters)
                if (cluster.device != null)
                    cluster.Bind(this, cluster.device);
    }
}

public sealed class MechClusterQuestObjective : IExposable
{
    internal int points;
    internal int hitPoints = -1;
    internal bool destroyed;
    internal Building device;

    internal void Bind(MechClusterQuestSite site, Building building)
    {
        device = building;
        var original = building.TryGetComp<CompCauseGameCondition>();
        if (original is MechClusterQuestDeviceEffect)
            return;
        // 仅替换这台实体设备的效果组件。世界地点持有唯一的原版效果源及其随机参数。
        var shared = new MechClusterQuestDeviceEffect { parent = building, site = site };
        shared.Initialize(original.props);
        building.AllComps.Remove(original);
        building.AllComps.Add(shared);
        if (building.GetComp<CompInitiatable>() is { } timer)
            timer.initiationDelayTicksOverride = 0;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref points, "points");
        Scribe_Values.Look(ref hitPoints, "hitPoints", -1);
        Scribe_Values.Look(ref destroyed, "destroyed");
        Scribe_References.Look(ref device, "device");
    }
}

internal sealed class MechClusterQuestDeviceEffect : CompCauseGameCondition
{
    internal MechClusterQuestSite site;
    public override bool Active => false;
    public override void CompTick() { }

    public override void Notify_SignalReceived(Signal signal) => site.ReceiveWakeSignal(signal);

    public override void PostDestroy(DestroyMode mode, Map previousMap) => site.DeviceDestroyed((Building)parent);

    public override string CompInspectStringExtra()
    {
        // 原版开发信息读取设备所在地图；世界效果源自身始终保存在地点内。
        return DebugSettings.godMode ? base.CompInspectStringExtra() :
            site.EffectSource?.TryGetComp<CompCauseGameCondition>()?.CompInspectStringExtra();
    }
}
