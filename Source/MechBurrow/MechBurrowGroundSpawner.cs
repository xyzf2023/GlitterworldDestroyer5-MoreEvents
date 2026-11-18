using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.MechBurrow
{
    public class MechBurrowGroundSpawner : BuildingGroundSpawner, IThingHolder
    {
        private ThingOwner<Thing> heldBuilding;
        private Sustainer tunnelSustainer;
        private Effecter sustainedEffecter;
        private int effectsGeneration;

        // 预警声音自行管理，保证提前移除后原版的延迟回调不会留下音效。
        protected override SoundDef SustainerSound => null;

        public MechBurrowGroundSpawner()
        {
            heldBuilding = new ThingOwner<Thing>(this, true, LookMode.Reference);
        }

        protected override void PostMakeInt()
        {
            base.PostMakeInt();
            HoldBuilding();
        }

        private void HoldBuilding()
        {
            if (thingToSpawn != null && !thingToSpawn.Spawned && !thingToSpawn.Destroyed)
            {
                if (thingToSpawn.holdingOwner != heldBuilding)
                {
                    heldBuilding.TryAddOrTransfer(thingToSpawn, false);
                }

                (thingToSpawn as Building_MechBurrow)?.HoldPendingMechanoids();
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            HoldBuilding();
            base.SpawnSetup(map, respawningAfterLoad);
            int generation = ++effectsGeneration;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (generation == effectsGeneration && Spawned && Map == map)
                {
                    SoundDef sound = def.building.groundSpawnerSustainerSound ?? SoundDefOf.Tunnel;
                    tunnelSustainer = sound.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
                    sustainedEffecter = DefDatabase<EffecterDef>.GetNamedSilentFail("EmergencePointSustained2X2")?.Spawn(this, map);
                }
            });
        }

        protected override void Tick()
        {
            if (tunnelSustainer != null && !tunnelSustainer.Ended)
            {
                tunnelSustainer.Maintain();
            }

            sustainedEffecter?.EffectTick(this, this);
            base.Tick();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            effectsGeneration++;
            tunnelSustainer?.End();
            tunnelSustainer = null;
            sustainedEffecter?.Cleanup();
            sustainedEffecter = null;
            base.DeSpawn(mode);
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return heldBuilding;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, heldBuilding);
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                HoldBuilding();
            }

            base.ExposeData();
            // 建筑已由原版 thingToSpawn 深存储，此容器只恢复持有关系。
            Scribe_Deep.Look(ref heldBuilding, "heldBuilding", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                heldBuilding ??= new ThingOwner<Thing>(this, true, LookMode.Reference);
                HoldBuilding();
            }
        }
    }
}
