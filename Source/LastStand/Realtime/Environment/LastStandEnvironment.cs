using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandEnvironment
{
    private const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags CallbackMethod = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static LastStandEnvironment()
    {
        Patch<Map>(nameof(Map.MapPreTick), nameof(BeforeMapPreTick));
        Patch<TickManager>(nameof(TickManager.RegisterAllTickabilityFor), nameof(BeforeThingTickRegistration));
        Patch<TickManager>(nameof(TickManager.DeRegisterAllTickabilityFor), nameof(BeforeThingTickRegistration));

        Patch<GenStep_Animals>(nameof(GenStep_Animals.Generate), nameof(BeforeMapArgumentTick));
        Patch<WildAnimalSpawner>(nameof(WildAnimalSpawner.WildAnimalSpawnerTick));
        Patch<WildPlantSpawner>(nameof(WildPlantSpawner.WildPlantSpawnerTick));
        Patch<WindManager>(nameof(WindManager.WindManagerTick));
        Patch<WeatherManager>(nameof(WeatherManager.WeatherManagerTick));
        Patch<WeatherManager>(nameof(WeatherManager.WeatherManagerUpdate));
        Patch<WeatherManager>(nameof(WeatherManager.TransitionTo), nameof(BeforeWeatherTransition));
        Patch<WeatherDecider>(nameof(WeatherDecider.WeatherDeciderTick));
        Patch<SkyManager>(nameof(SkyManager.SkyManagerUpdate), nameof(BeforeSkyUpdate));
        Patch<SteadyEnvironmentEffects>(nameof(SteadyEnvironmentEffects.SteadyEnvironmentEffectsTick), nameof(BeforeSteadyEffects));
        Patch<SteadyEnvironmentEffects>("DoCellSteadyEffects", nameof(BeforeCellSteadyEffects));
        Patch<TempTerrainManager>("DoCellSteadyEffects");
        Patch<WaterBodyTracker>(nameof(WaterBodyTracker.Tick));
        Patch<TileMutatorWorker_LavaFlow>(nameof(TileMutatorWorker_LavaFlow.Tick), nameof(BeforeMapArgumentTick));
        Patch<GameConditionManager>(nameof(GameConditionManager.GameConditionManagerTick), nameof(BeforeLocalConditionTick));
        Patch<ResourceCounter>(nameof(ResourceCounter.ResourceCounterTick));

        Patch<MapTemperature>(nameof(MapTemperature.MapTemperatureTick));
        Patch<MapTemperature>("get_OutdoorTemp", nameof(BeforeOutdoorTemperature));
        LastStandPatches.Register(typeof(Room).GetMethod(nameof(Room.MakeNew)),
            postfix: typeof(LastStandEnvironment).GetMethod(nameof(AfterRoomCreated), CallbackMethod));
        Patch<Room>("set_Temperature", nameof(BeforeRoomTemperatureWrite));
        Patch<Room>(nameof(Room.PushHeat), nameof(BeforeRoomHeat));
        LastStandPatches.Register(typeof(GenTemperature).GetMethod(nameof(GenTemperature.PushHeat),
            [typeof(IntVec3), typeof(Map), typeof(float)]),
            typeof(LastStandEnvironment).GetMethod(nameof(BeforePushHeatAtCell), CallbackMethod));
        LastStandBuildingPatches.Register();
    }

    internal static bool IsWall(Thing thing)
        => thing is Building building && (building.def.IsWall || building.def.building?.isNaturalRock == true ||
            building.def == ThingDefOf.CollapsedRocks);

    internal static void Begin(Map map)
    {
        if (GetBackgroundSite(map) is { } site)
            map.GetComponent<LastStandEnvironmentState>().Begin(site.BackgroundTemperature);
    }

    internal static void End(Map map)
    {
        if (map is { Disposed: false, Parent: LastStandSite })
            map.GetComponent<LastStandEnvironmentState>().End();
    }

    internal static LastStandSite GetBackgroundSite(Map map)
        => map?.Parent is LastStandSite { BackgroundActive: true } site ? site : null;

    internal static bool CanRunMapService(Map ___map) => GetBackgroundSite(___map) == null;

    internal static bool FreezesThing(Thing thing) => thing.def.category is ThingCategory.Plant or ThingCategory.Building;

    internal static void Patch<T>(string target, string callback = nameof(CanRunMapService))
        => LastStandPatches.Register(typeof(T).GetMethod(target, InstanceMethod),
            typeof(LastStandEnvironment).GetMethod(callback, CallbackMethod));

    private static void BeforeMapPreTick(Map __instance)
    {
        if (__instance.Parent is LastStandSite site)
            __instance.GetComponent<LastStandEnvironmentState>().SyncTickLists(site.BackgroundActive);
    }

    private static bool BeforeThingTickRegistration(Thing t)
    {
        if (!FreezesThing(t) || t.Map is not { Parent: LastStandSite } map)
            return true;
        return !map.GetComponent<LastStandEnvironmentState>().TicksSuspended;
    }

    private static bool BeforeWeatherTransition(WeatherManager __instance, WeatherDef newWeather)
        => newWeather == WeatherDefOf.Clear || GetBackgroundSite(__instance.map) == null;

    private static bool BeforeSkyUpdate(Map ___map)
        => GetBackgroundSite(___map) == null || ___map == Find.CurrentMap ||
            ___map.GetComponent<LastStandEnvironmentState>().TakeSkyUpdateSlot();

    private static bool BeforeSteadyEffects(Map ___map)
    {
        // 异象 DLC 复用原版的抽样循环处理死灵尘。其余地图可直接停掉整个环境抽样。
        return ModsConfig.AnomalyActive || GetBackgroundSite(___map) == null;
    }

    private static bool BeforeCellSteadyEffects(Map ___map, IntVec3 c)
    {
        if (GetBackgroundSite(___map) == null)
            return true;
        GasUtility.DoSteadyEffects(c, ___map);
        return false;
    }

    private static bool BeforeMapArgumentTick(Map map) => GetBackgroundSite(map) == null;

    private static bool BeforeLocalConditionTick(GameConditionManager __instance)
        => GetBackgroundSite(__instance.ownerMap) == null;

    private static bool BeforeOutdoorTemperature(Map ___map, ref float __result)
    {
        if (GetBackgroundSite(___map) is not { } site)
            return true;
        __result = site.BackgroundTemperature;
        return false;
    }

    private static void AfterRoomCreated(Map map, Room __result)
    {
        if (GetBackgroundSite(map) is { } site)
            __result.TempTracker.Temperature = site.BackgroundTemperature;
    }

    private static bool BeforeRoomTemperatureWrite(Room __instance) => GetBackgroundSite(__instance.Map) == null;

    private static bool BeforeRoomHeat(Room __instance, ref bool __result)
    {
        if (GetBackgroundSite(__instance.Map) == null)
            return true;
        __result = false;
        return false;
    }

    private static bool BeforePushHeatAtCell(Map map, ref bool __result)
    {
        if (GetBackgroundSite(map) == null)
            return true;
        __result = false;
        return false;
    }
}
