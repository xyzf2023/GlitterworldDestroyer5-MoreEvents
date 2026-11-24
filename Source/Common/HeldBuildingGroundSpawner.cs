using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME;

// 共享的破土预警生成器基类：统一管理预警音效、特效代次防重入以及未开口销毁时的级联清理。
public abstract class HeldBuildingGroundSpawner : BuildingGroundSpawner, IThingHolder
{
    private ThingOwner<Thing> heldBuilding;
    private Sustainer openingSustainer;
    private Effecter sustainedEffecter;
    private int effectGeneration;
    private bool completingSpawn;

    // 预警声音自行管理，保证提前移除后原版的延迟回调不会留下残留音效。
    protected override SoundDef SustainerSound => null;

    // 子类指定各自的存档节点名，保持既有存档完全兼容。
    protected abstract string HeldBuildingScribeLabel { get; }

    protected HeldBuildingGroundSpawner()
    {
        heldBuilding = new ThingOwner<Thing>(this, true, LookMode.Reference);
    }

    protected abstract SoundDef ResolveOpeningSound();

    protected abstract EffecterDef ResolveSustainedEffecter();

    protected virtual void OnBuildingHeld(Thing building)
    {
    }

    protected override void PostMakeInt()
    {
        base.PostMakeInt();
        HoldBuilding();
    }

    protected void HoldBuilding()
    {
        if (thingToSpawn != null && !thingToSpawn.Spawned && !thingToSpawn.Destroyed)
        {
            if (thingToSpawn.holdingOwner != heldBuilding)
                heldBuilding.TryAddOrTransfer(thingToSpawn, false);
            OnBuildingHeld(thingToSpawn);
        }
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        HoldBuilding();
        base.SpawnSetup(map, respawningAfterLoad);
        int generation = ++effectGeneration;
        LongEventHandler.ExecuteWhenFinished(delegate
        {
            if (generation != effectGeneration || !Spawned || Map != map)
                return;

            SoundDef sound = ResolveOpeningSound() ?? SoundDefOf.Tunnel;
            openingSustainer = sound.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
            sustainedEffecter = ResolveSustainedEffecter()?.Spawn(this, map);
        });
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        if (openingSustainer != null && !openingSustainer.Ended)
            openingSustainer.Maintain();
        sustainedEffecter?.EffectTick(this, this);

        // 原版先销毁预警点再生成持有的建筑。正常开口时保留建筑给原版生成流程接管。
        completingSpawn = TicksUntilSpawn <= 0;
        try
        {
            base.Tick();
        }
        finally
        {
            completingSpawn = false;
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        effectGeneration++;
        if (openingSustainer != null && !openingSustainer.Ended)
            openingSustainer.End();
        openingSustainer = null;
        sustainedEffecter?.Cleanup();
        sustainedEffecter = null;
        base.DeSpawn(mode);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        base.Destroy(mode);
        if (Destroyed && !completingSpawn)
            heldBuilding.ClearAndDestroyContents();
    }

    public ThingOwner GetDirectlyHeldThings() => heldBuilding;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, heldBuilding);
    }

    public override void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving)
            HoldBuilding();

        base.ExposeData();
        // 建筑主体已由原版 thingToSpawn 深存储，此容器仅恢复所有权引用链。
        Scribe_Deep.Look(ref heldBuilding, HeldBuildingScribeLabel, this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            heldBuilding ??= new ThingOwner<Thing>(this, true, LookMode.Reference);
            HoldBuilding();
        }
    }
}
