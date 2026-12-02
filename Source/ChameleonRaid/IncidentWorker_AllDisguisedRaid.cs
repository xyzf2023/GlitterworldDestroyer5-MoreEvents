using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class IncidentWorker_AllDisguisedRaid : IncidentWorker_ChameleonRaidBase
{
    private static readonly Action<Pawn, List<Pawn>> ApplyToRaidAction = Hediff_ChameleonDisguise.ApplyToRaid;

    protected override float RaidPointsMultiplier => MoreEventsMod.RaidStrength.allDisguisedRaid;

    protected override bool TryPrepareStrategy(IncidentParms parms, bool debug, bool select, float groupBasePoints)
    {
        if (ChameleonRaidDefOf.GD5ME_RaidDisguise == null || ChameleonRaidDefOf.GD5ME_ChameleonRaid == null
            || !base.FactionCanBeGroupSource(parms.faction, parms, desperate: debug)
            || !StandardMechRaidGroups.TrySelectStrategy(parms, select, groupBasePoints, IsSupportedArrival))
        {
            return false;
        }

        return !select || parms.raidArrivalMode != PawnsArrivalModeDefOf.EdgeDrop || TryPrepareDropCenter(parms);
    }

    private static bool IsSupportedArrival(PawnsArrivalModeDef mode)
    {
        return mode == PawnsArrivalModeDefOf.EdgeWalkIn || mode == PawnsArrivalModeDefOf.EdgeDrop;
    }

    private static bool TryPrepareDropCenter(IncidentParms parms)
    {
        Map map = (Map)parms.target;
        // 原版边缘空投找不到理想区域时会返回随机格，确认附近至少有一个合法落点。
        return parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms) && parms.spawnCenter.InBounds(map)
            && DropCellFinder.TryFindDropSpotNear(parms.spawnCenter, map, out _, allowFogged: true, canRoofPunch: true);
    }

    protected override Action<Pawn, List<Pawn>> PrepareDisguises()
    {
        return Hediff_ChameleonDisguise.HasAnyRaidAppearance() ? ApplyToRaidAction : null;
    }

    protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
    {
        return base.GetLetterText(parms, pawns) + "\n\n" + def.letterText;
    }
}
