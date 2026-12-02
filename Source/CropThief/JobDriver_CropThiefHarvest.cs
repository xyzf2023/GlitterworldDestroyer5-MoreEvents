using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace xyzf.GD5ME.CropThief;

public sealed class JobDriver_CropThiefHarvest : JobDriver
{
    private const TargetIndex CropIndex = TargetIndex.A;
    private const float PlantsXpPerTick = 0.085f;

    private float workDone;

    private Plant Crop => TargetThingA as Plant;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(job.GetTarget(CropIndex), job, errorOnFailed: errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => pawn.Downed || pawn.inventory == null || !CropThiefCrops.IsInOutdoorGrowingZone(Crop, Map));

        yield return Toils_Goto.GotoThing(CropIndex, PathEndMode.Touch);

        Toil harvest = ToilMaker.MakeToil(nameof(JobDriver_CropThiefHarvest));
        harvest.defaultCompleteMode = ToilCompleteMode.Never;
        harvest.initAction = () =>
        {
            if (CanHarvest(Crop))
                CropThiefFlight.NotifyHarvestStarted(pawn);
            else
                EndJobWith(JobCondition.Incompletable);
        };
        harvest.tickIntervalAction = Work;
        harvest.FailOnCannotTouch(CropIndex, PathEndMode.Touch);
        harvest.WithEffect(Crop?.def.plant.IsTree == true ? EffecterDefOf.Harvest_Tree : EffecterDefOf.Harvest_Plant, CropIndex);
        harvest.WithProgressBar(CropIndex, () => workDone / Math.Max(1f, Crop.def.plant.harvestWork), interpolateBetweenActorAndTarget: true);
        harvest.PlaySustainerOrSound(() => Crop.def.plant.soundHarvesting);
        harvest.activeSkill = () => SkillDefOf.Plants;
        yield return harvest;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref workDone, "workDone");
    }

    private bool CanHarvest(Plant crop)
    {
        return CropThiefCrops.CanHarvest(crop, Map) && !CropThiefFlight.WasHarvested(pawn, crop);
    }

    private void Work(int delta)
    {
        Plant crop = Crop;
        pawn.skills?.Learn(SkillDefOf.Plants, PlantsXpPerTick * delta);
        workDone += JobDriver_PlantWork.WorkDonePerTick(pawn, crop) * delta;
        if (workDone < crop.def.plant.harvestWork)
            return;

        // 工作期间可能增设屋顶、更改种植区或让作物失去产出资格。
        if (!CanHarvest(crop))
        {
            EndJobWith(JobCondition.Incompletable);
            return;
        }

        CollectYield(crop);
        crop.def.plant.soundHarvestFinish.PlayOneShot(pawn);
        Map map = Map;
        crop.PlantCollected(pawn, PlantDestructionMode.Chop);
        if (crop.Spawned)
        {
            Designation harvestDesignation = map.designationManager.DesignationOn(crop, DesignationDefOf.HarvestPlant);
            if (harvestDesignation != null)
                map.designationManager.RemoveDesignation(harvestDesignation);

            if (CropThiefCrops.CanYield(crop))
                CropThiefFlight.RememberHarvested(pawn, crop);
        }

        ReadyForNextToil();
    }

    private void CollectYield(Plant crop)
    {
        PlantProperties plant = crop.def.plant;
        ThingDef productDef = plant.harvestedThingDef;
        StatDef yieldStat = productDef.IsDrug || plant.drugForHarvestPurposes ? StatDefOf.DrugHarvestYield : StatDefOf.PlantHarvestYield;
        float yieldFactor = pawn.GetStatValue(yieldStat);
        if (pawn.RaceProps.Humanlike && plant.harvestFailable && !crop.Blighted && Rand.Value > yieldFactor)
        {
            MoteMaker.ThrowText((pawn.DrawPos + crop.DrawPos) / 2f, Map, "TextMote_HarvestFailed".Translate(), 3.65f);
            return;
        }

        int count = crop.YieldNow();
        if (yieldFactor > 1f)
            count = GenMath.RoundRandom(count * yieldFactor);

        if (count > 0)
        {
            Thing product = ThingMaker.MakeThing(productDef);
            product.stackCount = count;
            Find.QuestManager.Notify_PlantHarvested(pawn, product);
            Stow(product);
            pawn.records?.Increment(RecordDefOf.PlantsHarvested);
        }

        if (!crop.HarvestableNow)
            return;

        foreach (ThingComp comp in crop.AllComps)
        {
            foreach (ThingDefCountClass additionalYield in comp.GetAdditionalHarvestYield())
            {
                if (additionalYield.count <= 0)
                    continue;

                Thing product = ThingMaker.MakeThing(additionalYield.thingDef);
                product.stackCount = additionalYield.count;
                Stow(product);
            }
        }
    }

    private void Stow(Thing product)
    {
        ThingOwner inventory = pawn.inventory.innerContainer;
        int stackLimit = Math.Max(1, product.def.stackLimit);
        while (product.stackCount > stackLimit)
            AddStack(product.SplitOff(stackLimit));
        AddStack(product);

        void AddStack(Thing stack)
        {
            if (inventory.TryAdd(stack))
                return;

            Log.Error($"[GD5ME]采收者 {pawn} 的物品栏无法接收采收产物 {stack}。");
            stack.Destroy();
        }
    }
}
