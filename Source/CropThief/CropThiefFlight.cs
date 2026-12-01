using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.CropThief;

public sealed class CompProperties_CropThief : CompProperties
{
    public CompProperties_CropThief() => compClass = typeof(CropThiefFlight);
}

public sealed class CropThiefFlight : ThingComp
{
    private bool letterSent;
    private HashSet<int> harvestedPlants;

    internal static bool ActiveOn(Map map)
    {
        IncidentDef incident = DefDatabase<IncidentDef>.GetNamed(IncidentWorker_CropThief.DefName);
        ThingDef race = incident.pawnKind.race;
        if (map.listerThings.ThingsOfDef(race).Count != 0 || CropThiefDeparture.ActiveOn(map)
            || map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed(IncidentWorker_CropThief.IncomingDefName)).Count != 0)
            return true;

        // 降落物打开前还有一个短暂的落地运输舱，同一张图也不能在这时生成第二只。
        foreach (Thing thing in map.listerThings.ThingsOfDef(race.dropPodActive))
            if (thing is ActiveTransporter pod && pod.Contents?.sentTransporterDef == race)
                return true;

        return false;
    }

    internal static void NotifyHarvestStarted(Pawn pawn)
    {
        CropThiefFlight visit = pawn.GetComp<CropThiefFlight>();
        if (visit.letterSent)
            return;

        IncidentDef incident = DefDatabase<IncidentDef>.GetNamed(IncidentWorker_CropThief.DefName);
        visit.letterSent = true;
        Find.LetterStack.ReceiveLetter(incident.letterLabel, incident.letterText, incident.letterDef, pawn);
    }

    internal static bool WasHarvested(Pawn pawn, Plant plant) =>
        pawn.GetComp<CropThiefFlight>().harvestedPlants?.Contains(plant.thingIDNumber) == true;

    internal static void RememberHarvested(Pawn pawn, Plant plant)
    {
        // 少数作物收后仍然可以立刻采收，只记录这类植株，避免在原地反复取货。
        (pawn.GetComp<CropThiefFlight>().harvestedPlants ??= new()).Add(plant.thingIDNumber);
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref letterSent, "cropThiefLetterSent");
        Scribe_Collections.Look(ref harvestedPlants, "cropThiefHarvestedPlants", LookMode.Value);
    }
}

public sealed class JobGiver_CropThief : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Plant crop = CropThiefCrops.ClosestHarvestable(pawn);
        return crop == null ? JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("GD5ME_CropThiefLeave"))
            : JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("GD5ME_CropThiefHarvest"), crop);
    }
}

public sealed class JobDriver_CropThiefLeave : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        Toil leave = ToilMaker.MakeToil();
        leave.initAction = () =>
        {
            if (!CropThiefDeparture.TryLeave(pawn))
                EndJobWith(JobCondition.Errored);
        };
        leave.defaultCompleteMode = ToilCompleteMode.Never;
        yield return leave;
    }
}
