using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.CropThief;

public sealed class IncidentWorker_CropThief : IncidentWorker
{
    internal const string DefName = "GD5ME_CropThief";
    internal const string IncomingDefName = "GD5ME_CropThiefIncoming";
    private const float LandingRadius = 12f;

    private ThingDef TransporterDef => def.pawnKind?.race?.dropPodActive;
    private static ThingDef IncomingDef => DefDatabase<ThingDef>.GetNamedSilentFail(IncomingDefName);

    internal string ExecuteDebug(Map map)
    {
        DebugIncidentParms parms = new() { target = map };
        return TryExecute(parms) ? null : parms.FailureReason;
    }

    protected override bool CanFireNowSub(IncidentParms parms) => GetBlockReason(parms, out _) == null;

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        string failure = GetBlockReason(parms, out IntVec3 landingCell);
        if (failure == null && !SpawnArrival((Map)parms.target, landingCell))
            failure = "无法生成降落中的噬种天鲲。";

        if (parms is DebugIncidentParms debug)
            debug.FailureReason = failure;
        return failure == null;
    }

    private string GetBlockReason(IncidentParms parms, out IntVec3 landingCell)
    {
        landingCell = IntVec3.Invalid;
        if (parms.target is not Map { Disposed: false } map)
            return "当前地图无效。";
        if (parms is not DebugIncidentParms && !map.IsPlayerHome)
            return "当前地图不是玩家殖民地。";
        if (Faction.OfMechanoids is not { deactivated: false })
            return "当前世界没有可用的机械族巢穴派系。";
        if (TransporterDef?.thingClass is not { } transporterClass || !typeof(ActiveTransporter).IsAssignableFrom(transporterClass)
            || IncomingDef?.thingClass is not { } incomingClass || !typeof(DropPodIncoming).IsAssignableFrom(incomingClass))
            return "未加载噬种天鲲或其降落定义。";
        if (CropThiefFlight.ActiveOn(map))
            return "地图上已有一只偷菜天鲲正在进场、活动或离场。";

        bool hasCrops = false;
        foreach (Plant plant in CropThiefCrops.EligiblePlants(map))
        {
            hasCrops = true;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(plant.Position, LandingRadius, useCenter: false))
            {
                if (!IsSafeLandingCell(map, cell)
                    || !map.reachability.CanReach(cell, plant, PathEndMode.Touch, TraverseMode.NoPassClosedDoors, Danger.Deadly))
                    continue;

                landingCell = cell;
                return null;
            }
        }

        return hasCrops ? "合格作物附近没有安全且可通行的落点。" : "地图上没有合格的露天作物。";
    }

    private static bool IsSafeLandingCell(Map map, IntVec3 cell)
    {
        if (!cell.InBounds(map) || !cell.Standable(map) || cell.Roofed(map) || cell.Fogged(map))
            return false;

        foreach (Thing thing in cell.GetThingList(map))
        {
            if (thing is Building or Plant or Pawn or Fire || thing.def.IsBlueprint || thing.def.category == ThingCategory.Item)
                return false;
        }
        return true;
    }

    private bool SpawnArrival(Map map, IntVec3 landingCell)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(def.pawnKind, Faction.OfMechanoids,
            tile: map.Tile, forceGenerateNewPawn: true));
        if (pawn == null)
            return false;

        ActiveTransporter transporter = (ActiveTransporter)ThingMaker.MakeThing(TransporterDef);
        // 沿用原版舱体的安全卸载，飞行期间落点被占用时会优先在附近开舱。
        transporter.Contents = new ActiveTransporterInfo
        {
            sentTransporterDef = pawn.def,
            openDelay = 0,
            despawnPodBeforeSpawningThing = true,
            setRotation = Rot4.South
        };
        pawn.Rotation = Rot4.South;
        Skyfaller incoming = SkyfallerMaker.MakeSkyfaller(IncomingDef);
        if (transporter.Contents.innerContainer.TryAdd(pawn) && incoming.GetDirectlyHeldThings().TryAdd(transporter)
            && GenSpawn.Spawn(incoming, landingCell, map, Rot4.North)?.Spawned == true)
            return true;

        CropThiefDeparture.Discard(pawn);
        if (!incoming.Destroyed)
            incoming.Destroy();
        if (!transporter.Destroyed)
            transporter.Destroy();
        return false;
    }
}
