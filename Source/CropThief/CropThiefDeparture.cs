using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.CropThief;

[HarmonyPatchOnStartup]
internal static class CropThiefDeparture
{
    private const string DepartureDefName = "GD5ME_CropThiefDeparture";

    private static ThingDef DepartureDef => DefDatabase<ThingDef>.GetNamedSilentFail(DepartureDefName);

    static CropThiefDeparture()
    {
        if (DepartureDef == null)
            return;

        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        HarmonyHelper.Patch(typeof(FlyShipLeaving).GetMethod("LeaveMap", BindingFlags.Instance | BindingFlags.NonPublic, []),
            prefix: typeof(CropThiefDeparture).GetMethod(nameof(BeforeFlyShipLeavesMap), callbacks));
        HarmonyHelper.Patch(typeof(MapDeiniter).GetMethod(nameof(MapDeiniter.Deinit), [typeof(Map), typeof(bool)]),
            prefix: typeof(CropThiefDeparture).GetMethod(nameof(BeforeMapDeinit), callbacks));
    }

    internal static bool IsCropThief(Pawn pawn) => pawn?.def is CropThiefRaceDef;

    internal static bool ActiveOn(Map map) =>
        map != null && DepartureDef is { } def && map.listerThings.ThingsOfDef(def).Count > 0;

    internal static bool TryLeave(Pawn pawn)
    {
        if (pawn is not { Spawned: true, Dead: false, Destroyed: false } || !IsCropThief(pawn))
            return false;

        ThingDef def = DepartureDef;
        Map map = pawn.Map;
        IntVec3 cell = pawn.Position;
        if (def == null || !cell.InBounds(map))
            return false;

        // 保留闪融的起飞实例与运输容器结构，由原版容器深度保存机械体和库存。
        var cargo = (ActiveTransporter)ThingMaker.MakeThing(ThingDefOf.ActiveDropPod);
        cargo.Contents = new ActiveTransporterInfo { sentTransporterDef = pawn.def };
        var leaving = (FlyShipLeaving)SkyfallerMaker.MakeSkyfaller(def, cargo);
        leaving.createWorldObject = false;
        if (GenSpawn.Spawn(leaving, cell, map) is not { Spawned: true })
        {
            if (!leaving.Destroyed)
                leaving.Destroy();
            return false;
        }

        Rot4 rotation = pawn.Rotation;
        pawn.DeSpawn();
        if (cargo.Contents.innerContainer.TryAdd(pawn, canMergeWithExistingStacks: false))
            return true;

        leaving.Destroy();
        GenSpawn.Spawn(pawn, cell, map, rotation);
        Log.Error("[GD5ME]偷菜天鲲无法进入起飞容器，已放回原位置。");
        return false;
    }

    internal static void Discard(Pawn pawn)
    {
        if (!IsCropThief(pawn) || pawn.Dead)
            return;

        pawn.holdingOwner?.Remove(pawn);
        // 闪融的初始炮弹存放在机械体自己的飞行货舱，先清空以免退场时卸货。
        pawn.TryGetComp<CompTransporter>()?.GetDirectlyHeldThings()?.ClearAndDestroyContents();
        if (pawn.Spawned)
            pawn.DeSpawn();

        // 使用原版丢弃流程销毁库存与本体，防止 Pawn.Destroy 将其重新登记到世界列表。
        WorldPawns worldPawns = Find.WorldPawns;
        if (worldPawns.Contains(pawn))
            worldPawns.RemovePawn(pawn);
        if (!pawn.Discarded)
            worldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
    }

    private static bool BeforeFlyShipLeavesMap(FlyShipLeaving __instance)
    {
        if (__instance.def.defName != DepartureDefName)
            return true;

        // 原版离图会对舱内乘客执行 ExitMap，这架天鲲离图后直接丢弃。
        __instance.Destroy(DestroyMode.Vanish);
        return false;
    }

    private static void BeforeMapDeinit(Map __0)
    {
        // 原版清图会将地面和容器内的活体一并交给世界列表。移除前先记录专用载具。
        foreach (Pawn pawn in __0.mapPawns.AllPawns.Where(pawn => IsCropThief(pawn) && !pawn.Dead).ToArray())
        {
            Thing carrier = GetFlightCarrier(pawn);
            Discard(pawn);
            if (carrier is { Destroyed: false })
                carrier.Destroy(DestroyMode.Vanish);
        }
    }

    private static Thing GetFlightCarrier(Pawn pawn)
    {
        if (pawn.ParentHolder is not ActiveTransporterInfo { sentTransporterDef: CropThiefRaceDef, ParentHolder: ActiveTransporter pod })
            return null;

        if (pod.ParentHolder is Skyfaller skyfaller
            && skyfaller.def.defName is DepartureDefName or IncidentWorker_CropThief.IncomingDefName)
            return skyfaller;

        return pod.Spawned ? pod : null;
    }
}

public sealed class CompProperties_CropThiefDeparture : CompProperties
{
    public CompProperties_CropThiefDeparture() => compClass = typeof(CompCropThiefDeparture);
}

public sealed class CompCropThiefDeparture : ThingComp
{
    // 朝地图外飞行时，天空降落物先退场并执行组件回调，再销毁内层运输容器。
    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish) => DiscardPassenger();

    public override void PostDestroy(DestroyMode mode, Map previousMap) => DiscardPassenger();

    private void DiscardPassenger()
    {
        if (parent is not FlyShipLeaving leaving || leaving.innerContainer.Count == 0
            || leaving.innerContainer[0] is not ActiveTransporter cargo
            || cargo.Contents?.innerContainer is not { Count: > 0 } contents
            || contents[0] is not Pawn pawn)
            return;

        CropThiefDeparture.Discard(pawn);
    }
}
