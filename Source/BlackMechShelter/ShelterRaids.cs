using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.BlackMechShelter;

internal static class ShelterRaids
{
    internal static bool CanUseMap(Map map)
    {
        Faction hive = Faction.OfMechanoids;
        return map != null && !map.Disposed && map.IsPlayerHome && map.Tile.Valid
            && hive != null && !hive.deactivated && !hive.def.raidsForbidden && hive.HostileTo(Faction.OfPlayer)
            && hive.def.pawnGroupMakers?.Any(group => group.kindDef == PawnGroupKindDefOf.Combat) == true
            && (hive.def.raidArrivalLayerWhitelist.NullOrEmpty() || hive.def.raidArrivalLayerWhitelist.Contains(map.Tile.LayerDef))
            && (hive.def.raidArrivalLayerBlacklist.NullOrEmpty() || !hive.def.raidArrivalLayerBlacklist.Contains(map.Tile.LayerDef))
            && PawnsArrivalModeDefOf.EdgeWalkIn.Worker.CanUseOnMap(map);
    }

    internal static bool TrySend(Map map, Quest quest, Pawn visitor, float points)
    {
        if (!CanUseMap(map) || (IncidentDefOf.RaidEnemy.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
            return false;

        // 传入任务已计算的本波点数，机械巢的战斗编组继续交由原版袭击流程处理。
        IncidentParms parms = new()
        {
            target = map,
            faction = Faction.OfMechanoids,
            points = points,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
            customLetterText = "{BASETEXT}\n\n" + "GD5ME_ShelterRaidPursuit".Translate(visitor.LabelShort),
            forced = true,
            quest = quest
        };
        return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
    }
}
