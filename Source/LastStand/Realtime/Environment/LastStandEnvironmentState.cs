using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.LastStand;

public sealed class LastStandEnvironmentState : MapComponent
{
    private const int HiddenSkyUpdateInterval = 60;

    private WeatherDef savedWeather;
    private WeatherDef savedLastWeather;
    private int savedWeatherAge;
    private int nextSkyUpdate;
    private int anomalyCycleIndex;
    private bool prepared;

    internal bool TicksSuspended { get; private set; }

    public LastStandEnvironmentState(Map map) : base(map) { }

    public override void FinalizeInit()
    {
        if (map.Parent is LastStandSite site)
        {
            if (site.BackgroundActive)
                Begin(site.BackgroundTemperature);
            LastStandEnvironment.SyncSite(site);
        }
    }

    public override void ExposeData()
    {
        Scribe_Defs.Look(ref savedWeather, "backgroundSavedWeather");
        Scribe_Defs.Look(ref savedLastWeather, "backgroundSavedLastWeather");
        Scribe_Values.Look(ref savedWeatherAge, "backgroundSavedWeatherAge");
    }

    internal void Begin(float temperature)
    {
        if (prepared)
            return;

        WeatherManager weather = map.weatherManager;
        if (savedWeather == null)
        {
            savedWeather = weather.curWeather;
            savedLastWeather = weather.lastWeather;
            savedWeatherAge = weather.curWeatherAge;
        }

        weather.EndAllSustainers();
        weather.eventHandler.LiveEventsListForReading.Clear();
        weather.curWeather = WeatherDefOf.Clear;
        weather.lastWeather = WeatherDefOf.Clear;
        weather.curWeatherAge = 0;
        weather.ResetSkyTargetLerpCache();
        nextSkyUpdate = 0;
        // 直接初始化房间的热缓存，室温查询继续使用原版读取路径。
        foreach (Room room in map.regionGrid.AllRooms)
            room.TempTracker.Temperature = temperature;
        map.mapTemperature.Drawer.SetDirty();
        map.reachability.ClearCache();
        prepared = true;
    }

    internal void End()
    {
        prepared = false;
        if (savedWeather == null)
            return;

        WeatherManager weather = map.weatherManager;
        weather.curWeather = savedWeather;
        weather.lastWeather = savedLastWeather ?? savedWeather;
        weather.curWeatherAge = savedWeatherAge;
        weather.ResetSkyTargetLerpCache();
        savedWeather = null;
        savedLastWeather = null;
        savedWeatherAge = 0;
        map.mapTemperature.Drawer.SetDirty();
        map.reachability.ClearCache();
    }

    internal void TickAnomalyGas()
    {
        int area = map.Area;
        int count = Mathf.CeilToInt(area * 0.0006f);
        for (int i = 0; i < count; i++)
        {
            if (anomalyCycleIndex >= area)
                anomalyCycleIndex = 0;
            GasUtility.DoSteadyEffects(map.cellsInRandomOrder.Get(anomalyCycleIndex), map);
            anomalyCycleIndex++;
        }
    }

    internal void SyncTickLists(bool suspend)
    {
        if (TicksSuspended == suspend)
            return;

        // 地图前置更新先于三个实体 Tick 列表处理队列，避免同一物体的注销和恢复落入同一批次。
        TicksSuspended = false;
        TickManager ticks = Find.TickManager;
        foreach (Thing thing in map.listerThings.AllThings)
        {
            if (!LastStandEnvironment.FreezesThing(thing))
                continue;
            if (suspend)
                ticks.DeRegisterAllTickabilityFor(thing);
            else
                ticks.RegisterAllTickabilityFor(thing);
        }
        TicksSuspended = suspend;
    }

    internal bool TakeSkyUpdateSlot()
    {
        int tick = Find.TickManager.TicksGame;
        if (tick < nextSkyUpdate)
            return false;
        nextSkyUpdate = tick + HiddenSkyUpdateInterval;
        return true;
    }
}
