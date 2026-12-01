using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.CropThief;

internal static class CropThiefCrops
{
    private const float MinimumGrowth = 0.66f;
    private const float SearchRadius = 30f;

    internal static IEnumerable<Plant> EligiblePlants(Map map)
    {
        Dictionary<(Zone_Growing, ThingDef), bool> menuChecks = new();
        foreach (Zone zone in map.zoneManager.AllZones)
        {
            if (zone is not Zone_Growing growingZone)
                continue;

            foreach (IntVec3 cell in growingZone.Cells)
            {
                if (cell.Roofed(map))
                    continue;

                Plant plant = cell.GetPlant(map);
                if (CanYield(plant) && IsInPlantingMenu(plant.def, growingZone, menuChecks))
                    yield return plant;
            }
        }
    }

    internal static Plant ClosestHarvestable(Pawn pawn)
    {
        if (!pawn.Spawned || pawn.inventory == null)
            return null;

        Map map = pawn.Map;
        Dictionary<(Zone_Growing, ThingDef), bool> menuChecks = new();
        // 原版径向表按距离递增，找到第一个符合条件的目标即可停止。
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, SearchRadius, useCenter: true))
        {
            if (!cell.InBounds(map) || cell.GetZone(map) is not Zone_Growing zone || cell.Roofed(map))
                continue;

            Plant plant = cell.GetPlant(map);
            if (CanYield(plant) && !CropThiefFlight.WasHarvested(pawn, plant) && IsInPlantingMenu(plant.def, zone, menuChecks)
                && pawn.CanReserve(plant) && pawn.CanReach(plant, PathEndMode.Touch, Danger.Deadly))
                return plant;
        }

        return null;
    }

    internal static bool IsInOutdoorGrowingZone(Plant plant, Map map)
    {
        return plant is { Spawned: true } && plant.Map == map && plant.Position.GetZone(map) is Zone_Growing
            && !plant.Position.Roofed(map);
    }

    internal static bool CanHarvest(Plant plant, Map map)
    {
        return IsInOutdoorGrowingZone(plant, map) && CanYield(plant)
            && IsInPlantingMenu(plant.def, (Zone_Growing)plant.Position.GetZone(map));
    }

    internal static bool CanYield(Plant plant)
    {
        return plant != null && plant.Growth >= MinimumGrowth && plant.def.plant.harvestedThingDef != null
            && plant.CanYieldNow();
    }

    private static bool IsInPlantingMenu(ThingDef plantDef, Zone_Growing zone)
    {
        // 和玩家打开这块地的种植菜单共用候选列表，包括其他模组增删的品种。
        return Command_SetPlantToGrow.IsPlantAvailable(plantDef, zone.Map)
            && PlantUtility.ValidPlantTypesForGrowers([zone]).Contains(plantDef);
    }

    private static bool IsInPlantingMenu(ThingDef plantDef, Zone_Growing zone, Dictionary<(Zone_Growing, ThingDef), bool> menuChecks)
    {
        // 种植区的污染判定可能遍历整块地，同一轮只检查一次相同品种。
        var key = (zone, plantDef);
        if (!menuChecks.TryGetValue(key, out bool inMenu))
        {
            inMenu = IsInPlantingMenu(plantDef, zone);
            menuChecks.Add(key, inMenu);
        }

        return inMenu;
    }
}
