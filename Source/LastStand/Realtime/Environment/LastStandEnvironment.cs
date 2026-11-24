using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandEnvironment
{
    private const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags CallbackMethod = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly HashSet<LastStandSite> TrackedSites = new();
    private static Game trackedGame;
    private static int activeBackgroundCount;
    private static int activeRealtimeCount;
    private static int suspendedTickMapCount;

    internal static bool HasActiveBackground => activeBackgroundCount > 0 && ReferenceEquals(trackedGame, Current.Game);
    internal static bool HasRealtimeBattlefield => activeRealtimeCount > 0 && ReferenceEquals(trackedGame, Current.Game);
    private static bool NeedsTickListSync => (activeBackgroundCount > 0 || suspendedTickMapCount > 0)
        && ReferenceEquals(trackedGame, Current.Game);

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
        Patch<WaterBodyTracker>(nameof(WaterBodyTracker.Tick));
        if (ModsConfig.OdysseyActive)
        {
            Patch<TempTerrainManager>("DoCellSteadyEffects");
            Patch<TileMutatorWorker_LavaFlow>(nameof(TileMutatorWorker_LavaFlow.Tick), nameof(BeforeMapArgumentTick));
        }
        Patch<GameConditionManager>(nameof(GameConditionManager.GameConditionManagerTick), nameof(BeforeLocalConditionTick));
        Patch<ResourceCounter>(nameof(ResourceCounter.ResourceCounterTick));

        Patch<MapTemperature>(nameof(MapTemperature.MapTemperatureTick));
        Patch<MapTemperature>("get_OutdoorTemp", nameof(BeforeOutdoorTemperature));
        HarmonyHelper.Patch(typeof(Room).GetMethod(nameof(Room.MakeNew)),
            postfix: typeof(LastStandEnvironment).GetMethod(nameof(AfterRoomCreated), CallbackMethod));
        Patch<Room>("set_Temperature", nameof(BeforeRoomTemperatureWrite));
        Patch<Room>(nameof(Room.PushHeat), nameof(BeforeRoomHeat));
        HarmonyHelper.Patch(typeof(GenTemperature).GetMethod(nameof(GenTemperature.PushHeat),
            [typeof(IntVec3), typeof(Map), typeof(float)]),
            typeof(LastStandEnvironment).GetMethod(nameof(BeforePushHeatAtCell), CallbackMethod));
        LastStandBuildingPatches.Register();
    }

    internal static void ClearSessionCache()
    {
        TrackedSites.Clear();
        trackedGame = null;
        activeBackgroundCount = 0;
        activeRealtimeCount = 0;
        suspendedTickMapCount = 0;
    }

    internal static void SyncSite(LastStandSite site)
    {
        Game game = Current.Game;
        if (!ReferenceEquals(trackedGame, game))
        {
            TrackedSites.Clear();
            trackedGame = game;
            activeBackgroundCount = 0;
            activeRealtimeCount = 0;
            suspendedTickMapCount = 0;
        }

        if (site != null)
        {
            bool keep = !site.Destroyed && site.Spawned
                && (site.BackgroundActive || site.RealtimeBattlefield || site.HasSuspendedTicks);
            if (keep)
                TrackedSites.Add(site);
            else
                TrackedSites.Remove(site);
        }

        RecountTrackedSites();
    }

    private static void RecountTrackedSites()
    {
        int bg = 0;
        int rt = 0;
        int suspended = 0;
        TrackedSites.RemoveWhere(static s => s == null || s.Destroyed || !s.Spawned);
        foreach (LastStandSite s in TrackedSites)
        {
            if (s.BackgroundActive)
                bg++;
            if (s.RealtimeBattlefield)
                rt++;
            if (s.HasSuspendedTicks)
                suspended++;
        }
        activeBackgroundCount = bg;
        activeRealtimeCount = rt;
        suspendedTickMapCount = suspended;
    }

    internal static bool IsWall(Thing thing)
        => thing is Building building && (building.def.IsWall || building.def.building?.isNaturalRock == true ||
            building.def == ThingDefOf.CollapsedRocks);

    internal static void Begin(Map map)
    {
        if (map?.Parent is LastStandSite { BackgroundActive: true } site)
        {
            site.GetEnvironmentState(map).Begin(site.BackgroundTemperature);
            SyncSite(site);
        }
    }

    internal static void End(Map map)
    {
        if (map is { Disposed: false, Parent: LastStandSite site })
        {
            site.GetEnvironmentState(map).End();
            SyncSite(site);
        }
    }

    internal static LastStandSite GetBackgroundSite(Map map)
        => HasActiveBackground && map?.Parent is LastStandSite { BackgroundActive: true } site ? site : null;

    internal static bool IsBackgroundMap(Map map) => GetBackgroundSite(map) != null;

    internal static bool CanRunMapService(Map ___map) => GetBackgroundSite(___map) == null;

    internal static bool FreezesThing(Thing thing) => thing.def.category is ThingCategory.Plant or ThingCategory.Building;

    internal static void Patch<T>(string target, string callback = nameof(CanRunMapService))
        => HarmonyHelper.Patch(typeof(T).GetMethod(target, InstanceMethod),
            typeof(LastStandEnvironment).GetMethod(callback, CallbackMethod));

    private static void BeforeMapPreTick(Map __instance)
    {
        if (!NeedsTickListSync || __instance.Parent is not LastStandSite site)
            return;

        LastStandEnvironmentState state = site.GetEnvironmentState(__instance);
        bool suspend = site.BackgroundActive;
        if (state.TicksSuspended != suspend)
        {
            state.SyncTickLists(suspend);
            SyncSite(site);
        }
    }

    private static bool BeforeThingTickRegistration(Thing t)
    {
        if (!NeedsTickListSync || !FreezesThing(t) || t.Map is not { Parent: LastStandSite site } map)
            return true;
        return !site.GetEnvironmentState(map).TicksSuspended;
    }

    private static bool BeforeWeatherTransition(WeatherManager __instance, WeatherDef newWeather)
        => newWeather == WeatherDefOf.Clear || GetBackgroundSite(__instance.map) == null;

    private static bool BeforeSkyUpdate(Map ___map)
    {
        if (GetBackgroundSite(___map) is not { } site || ___map == Find.CurrentMap)
            return true;
        return site.GetEnvironmentState(___map).TakeSkyUpdateSlot();
    }

    private static bool BeforeSteadyEffects(Map ___map)
    {
        if (GetBackgroundSite(___map) is not { } site)
            return true;
        // 异象 DLC 仅保留死灵尘的随机抽样处理，直接在外层接管，避免挂在内层 DoCellSteadyEffects 循环上。
        if (ModsConfig.AnomalyActive)
            site.GetEnvironmentState(___map).TickAnomalyGas();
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
