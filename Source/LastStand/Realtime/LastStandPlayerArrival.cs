using System;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandPlayerArrival
{
    static LastStandPlayerArrival()
    {
        const BindingFlags callbacks = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo Callback(string name) => typeof(LastStandPlayerArrival).GetMethod(name, callbacks);

        LastStandPatches.Register(typeof(CaravanEnterMapUtility).GetMethod(nameof(CaravanEnterMapUtility.Enter),
                [typeof(Caravan), typeof(Map), typeof(Func<Pawn, IntVec3>), typeof(CaravanDropInventoryMode), typeof(bool)]),
            Callback(nameof(BeforeCaravanEnter)), Callback(nameof(AfterCaravanEnter)));
        LastStandPatches.Register(typeof(Skyfaller).GetMethod(nameof(Skyfaller.SpawnSetup)),
            postfix: Callback(nameof(AfterTransporterSpawn)));

        if (ModsConfig.OdysseyActive)
        {
            LastStandPatches.Register(typeof(WorldComponent_GravshipController)
                    .GetMethod(nameof(WorldComponent_GravshipController.InitiateLanding)),
                postfix: Callback(nameof(AfterGravshipConfirmed)));
            LastStandPatches.Register(typeof(WorldComponent_GravshipController)
                    .GetMethod("AbortLanding", BindingFlags.Instance | BindingFlags.NonPublic),
                Callback(nameof(BeforeGravshipAbort)), Callback(nameof(AfterGravshipAbort)));
            LastStandPatches.Register(typeof(WorldComponent_GravshipController)
                    .GetMethod("LandingEnded", BindingFlags.Instance | BindingFlags.NonPublic),
                Callback(nameof(BeforeGravshipLandingEnded)), Callback(nameof(AfterGravshipLandingEnded)));
        }
    }

    internal static bool IsGravshipLandingMap(Map map)
    {
        if (!ModsConfig.OdysseyActive || map == null || Find.World == null)
            return false;

        // 原版需要在玩家确认落点之前渲染目的地。既有地图由控制器记录，新生成的地图有落点标记。
        return Find.GravshipController?.landingMap == map ||
            (ThingDefOf.GravshipLandingMarker is { } marker && map.listerThings.ThingsOfDef(marker).Count > 0) ||
            (WorldComponent_GravshipController.CutsceneInProgress && Find.CurrentGravship?.destinationTile == map.Tile);
    }

    private static LastStandQuestPart AwaitingPlayer(Map map) =>
        map?.Parent is LastStandSite { Encounter: { Realtime: true, PlayerArrived: false } encounter } ? encounter : null;

    private static void BeforeCaravanEnter(Caravan caravan, Map map, out Pawn[] __state)
    {
        __state = AwaitingPlayer(map) != null && caravan?.Faction == Faction.OfPlayer
            ? caravan.PawnsListForReading.ToArray()
            : null;
    }

    private static void AfterCaravanEnter(Map map, Pawn[] __state)
    {
        if (__state?.Any(pawn => pawn is { Spawned: true } && pawn.Map == map) == true)
            AwaitingPlayer(map)?.PlayerEntered(map);
    }

    private static void AfterTransporterSpawn(Skyfaller __instance, Map map, bool respawningAfterLoad)
    {
        if (respawningAfterLoad || __instance is not (DropPodIncoming or ShuttleIncoming) ||
            !__instance.Spawned || __instance.BeingTransportedOnGravship || AwaitingPlayer(map) is not { } encounter)
            return;

        // 投放完成即已到访。在打开舱门之前交接，避免最后一刻抵达的运输器随地图被移除。
        if (ThingOwnerUtility.GetAllThingsRecursively(__instance).OfType<Pawn>()
            .Any(pawn => !pawn.Dead && pawn.Faction == Faction.OfPlayer && pawn.MapHeld == map))
            encounter.PlayerEntered(map);
    }

    private static void AfterGravshipConfirmed(Gravship gravship, Map map)
    {
        if (gravship?.Engine?.Faction != Faction.OfPlayer || map?.Parent is not LastStandSite site)
            return;

        // 确认时原版暂时锁定时间控制，着陆过场也已强制暂停游戏刻。
        LastStandQuestPart encounter = AwaitingPlayer(map);
        encounter?.PlayerEntered(map, pause: false);
        if (encounter?.PlayerArrived == true || site.KeepUnvisitedBattlefieldForLanding(map))
            site.PauseAfterGravshipLanding = true;
    }

    private static void BeforeGravshipAbort(WorldComponent_GravshipController __instance, out LastStandSite __state)
    {
        __state = __instance.landingMap?.Parent as LastStandSite;
    }

    private static void AfterGravshipAbort(LastStandSite __state)
    {
        // 原版找不到备降地时仍保留落点确认，地点回收会再次检查地图是否正在使用。
        __state?.RemoveUnvisitedBattlefield();
    }

    private static void BeforeGravshipLandingEnded(Map ___map, out bool __state)
    {
        __state = ___map?.Parent is LastStandSite { PauseAfterGravshipLanding: true };
        if (__state)
            ((LastStandSite)___map.Parent).PauseAfterGravshipLanding = false;
    }

    private static void AfterGravshipLandingEnded(bool __state)
    {
        if (__state)
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
    }
}
