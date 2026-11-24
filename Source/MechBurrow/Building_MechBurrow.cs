using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.MechBurrow
{
    public class Building_MechBurrow : Crater, IThingHolder
    {
        public List<Pawn> emergingMechanoids = new List<Pawn>();

        private ThingOwner<Pawn> pendingMechanoids;
        private int collapseTick;
        private bool spawnQueueSubmitted;

        private static readonly IntRange CollapseTicksRange = new IntRange(720000, 1200000);

        public Building_MechBurrow()
        {
            pendingMechanoids = new ThingOwner<Pawn>(this, false, LookMode.Reference);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (respawningAfterLoad)
            {
                return;
            }

            collapseTick = Find.TickManager.TicksGame + CollapseTicksRange.RandomInRange;
            if (!spawnQueueSubmitted)
            {
                HoldPendingMechanoids();
                FlushSpawnQueue();
            }
        }

        internal void HoldPendingMechanoids()
        {
            if (spawnQueueSubmitted || emergingMechanoids == null)
            {
                return;
            }

            for (int i = 0; i < emergingMechanoids.Count; i++)
            {
                Pawn pawn = emergingMechanoids[i];
                if (pawn != null && !pawn.Destroyed && !pawn.Spawned && pawn.holdingOwner != pendingMechanoids)
                {
                    pendingMechanoids.TryAddOrTransfer(pawn, false);
                }
            }
        }

        private void FlushSpawnQueue()
        {
            if (emergingMechanoids.NullOrEmpty())
            {
                spawnQueueSubmitted = true;
                return;
            }

            Map map = Map;
            // 3x3 坑洞向内收缩 1 格即中心起跳点，避免按大坑尺寸收缩导致矩形宽高反转。
            CellRect emergenceRect = GenAdj.OccupiedRect(Position, Rot4.North, def.Size).ContractedBy(1);
            bool hasEmergenceRect = emergenceRect.Width > 0 && emergenceRect.Height > 0;
            List<Thing> thingsToSpawn = new List<Thing>(emergingMechanoids.Count);
            List<IntVec3> spawnPositions = new List<IntVec3>(emergingMechanoids.Count);

            // 提交后由地图保存飞行器与剩余队列，洞口填平不再影响出怪。
            spawnQueueSubmitted = true;
            for (int i = 0; i < emergingMechanoids.Count; i++)
            {
                Pawn pawn = emergingMechanoids[i];
                if (pawn == null || pawn.Destroyed)
                {
                    continue;
                }

                // 单位、飞行器和延迟队列统一使用同一坐标。
                IntVec3 origin = hasEmergenceRect ? emergenceRect.RandomCell : Position;
                if (CellFinder.TryFindRandomCellNear(Position, map, def.size.x / 2 + 1,
                    cell => cell.InBounds(map) && !cell.Fogged(map) && cell.Walkable(map) && !cell.Impassable(map),
                    out IntVec3 destination))
                {
                    GenSpawn.Spawn(pawn, origin, map);
                    pawn.rotationTracker?.FaceCell(destination);
                    thingsToSpawn.Add(PawnFlyer.MakeFlyer(ThingDefOf.PawnFlyer_Stun, pawn, destination,
                        null, null, false, origin.ToVector3() + new Vector3(0f, 0f, -1f)));
                }
                else
                {
                    // 附近没有落点时仍保留该单位，由同一队列直接在起跳格生成。
                    pawn.holdingOwner?.Remove(pawn);
                    thingsToSpawn.Add(pawn);
                }

                spawnPositions.Add(origin);
            }

            emergingMechanoids.Clear();
            if (thingsToSpawn.Count == 0)
            {
                return;
            }

            Lord lord = LordMaker.MakeNewLord(Faction.OfMechanoids,
                new LordJob_AssaultColony(Faction.OfMechanoids, canKidnap: false,
                    canTimeoutOrFlee: false, canSteal: false), map);
            SpawnRequest request = new SpawnRequest(thingsToSpawn, spawnPositions, 1, 1f, lord)
            {
                initialDelay = 180
            };
            map.deferredSpawner.AddRequest(request);
        }

        public override void TickLong()
        {
            base.TickLong();
            if (Spawned && Find.TickManager.TicksGame > collapseTick)
            {
                Messages.Message("GD5ME_MechBurrowCollapsed".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent,
                    historical: false);
                FillIn();
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return pendingMechanoids;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, pendingMechanoids);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                HoldPendingMechanoids();
            }

            // 列表深存储单位，容器只保存引用，保证预警期间的所有权链且不重复保存单位。
            Scribe_Collections.Look(ref emergingMechanoids, "emergingMechanoids", LookMode.Deep);
            Scribe_Deep.Look(ref pendingMechanoids, "pendingMechanoids", this);
            Scribe_Values.Look(ref collapseTick, "collapseTick", 0);
            Scribe_Values.Look(ref spawnQueueSubmitted, "spawnQueueSubmitted", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                emergingMechanoids ??= new List<Pawn>();
                pendingMechanoids ??= new ThingOwner<Pawn>(this, false, LookMode.Reference);
                emergingMechanoids.RemoveAll(pawn => pawn == null || pawn.Destroyed);
                HoldPendingMechanoids();
            }
        }
    }
}
