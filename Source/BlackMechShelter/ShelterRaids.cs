using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.BlackMechShelter;

internal static class ShelterRaids
{
    private static readonly float[] Multipliers = { 1.5f, 1.5f, 2f, 2.5f };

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

    internal static bool TrySend(Map map, Quest quest, Pawn visitor, int waveIndex, float basePoints)
    {
        if (!CanUseMap(map) || (IncidentDefOf.RaidEnemy.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
            return false;

        // 只指定本任务的倍率，机械巢自身的点数设置及战斗编组继续交由原版袭击流程处理。
        IncidentParms parms = new()
        {
            target = map,
            faction = Faction.OfMechanoids,
            points = basePoints * Multipliers[waveIndex],
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
            customLetterText = "{BASETEXT}\n\n" + "GD5ME_ShelterRaidPursuit".Translate(visitor.LabelShort),
            forced = true,
            quest = quest
        };
        return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
    }
}
