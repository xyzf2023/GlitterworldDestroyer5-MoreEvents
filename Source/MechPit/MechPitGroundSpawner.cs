using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.MechPit;

public sealed class MechPitGroundSpawner : BuildingGroundSpawner, IThingHolder
{
    private ThingOwner<Thing> heldPit;
    private Sustainer openingSustainer;
    private Effecter sustainedEffecter;
    private int effectGeneration;
    private bool completingSpawn;

    // 自行维护预警特效和声音，提前移除时结束特效，并拦住尚未触发的延迟回调。
    protected override SoundDef SustainerSound => null;

    public MechPitGroundSpawner()
    {
        heldPit = new ThingOwner<Thing>(this, true, LookMode.Reference);
    }

    protected override void PostMakeInt()
    {
        base.PostMakeInt();
        HoldPit();
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        HoldPit();
        base.SpawnSetup(map, respawningAfterLoad);
        int generation = ++effectGeneration;
        LongEventHandler.ExecuteWhenFinished(delegate
        {
            if (generation != effectGeneration || !Spawned || Map != map)
                return;

            SoundDef openingSound = ModsConfig.AnomalyActive
                ? DefDatabase<SoundDef>.GetNamedSilentFail("PitGateOpening")
                : null;
            openingSustainer = (openingSound ?? SoundDefOf.Tunnel)
                .TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
            sustainedEffecter = DefDatabase<EffecterDef>.GetNamed("EmergencePointSustained8X8").Spawn(this, map);
        });
    }

    protected override void Spawn(Map map, IntVec3 pos)
    {
        base.Spawn(map, pos);
        if (thingToSpawn is { Spawned: true })
            Find.LetterStack.ReceiveLetter("GD5ME_MechPitOpenedLabel".Translate(), "GD5ME_MechPitOpenedText".Translate(),
                LetterDefOf.NegativeEvent, new TargetInfo(thingToSpawn));
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        if (openingSustainer != null && !openingSustainer.Ended)
            openingSustainer.Maintain();
        sustainedEffecter?.EffectTick(this, this);

        // 原版先销毁预警点，再生成持有的坑。正常开口时把坑留给原版生成逻辑接管。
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
            heldPit.ClearAndDestroyContents();
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            if (gizmo is Command_Action command && command.defaultLabel == "DEV: Set spawn delay")
            {
                command.defaultLabel = "DEV：立刻出坑";
                command.action = delegate
                {
                    if (!Spawned)
                        return;

                    secondarySpawnTick = Find.TickManager.TicksGame;
                    Tick();
                };
            }
            yield return gizmo;
        }
    }

    public ThingOwner GetDirectlyHeldThings() => heldPit;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, heldPit);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        // 原版深存坑建筑，容器只记录引用，保持从待出单位到地图的持有链。
        Scribe_Deep.Look(ref heldPit, "heldPit", this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            heldPit ??= new ThingOwner<Thing>(this, true, LookMode.Reference);
            HoldPit();
        }
    }

    private void HoldPit()
    {
        if (thingToSpawn != null && !thingToSpawn.Spawned && !thingToSpawn.Destroyed
            && thingToSpawn.holdingOwner != heldPit)
            heldPit.TryAddOrTransfer(thingToSpawn, false);
    }
}
