using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

internal static class MechBurrowPawnGroups
{
    internal const float PointsPerBurrow = 1000f;

    internal static List<PawnGroupMaker> GetEligibleGroups(PawnGroupMakerParms parms)
    {
        List<PawnGroupMaker> result = new();
        if (parms.faction?.def.pawnGroupMakers == null)
            return result;

        foreach (PawnGroupMaker original in parms.faction.def.pawnGroupMakers)
        {
            if (original.kindDef != PawnGroupKindDefOf.Combat || original.options == null)
                continue;

            // 只创建本事件的临时编组，不修改派系共享的原版或其他模组定义。
            PawnGroupMaker filtered = new()
            {
                kindDef = original.kindDef,
                commonality = original.commonality,
                disallowedStrategies = original.disallowedStrategies,
                maxTotalPoints = original.maxTotalPoints,
                options = original.options.Where(IsAllowed).ToList(),
                traders = original.traders,
                carriers = original.carriers,
                guards = original.guards
            };
            if (filtered.options.Count > 0 && filtered.CanGenerateFrom(parms))
                result.Add(filtered);
        }
        return result;
    }

    internal static bool TryGenerate(PawnGroupMakerParms parms,
        List<PawnGroupMaker> groups, out List<Pawn> pawns)
    {
        pawns = null;
        if (!groups.TryRandomElementByWeight(group => group.commonality, out PawnGroupMaker selected))
            return false;

        // 每洞独立使用原版购兵、单兵上限和组内数量限制，正常的购兵零头直接保留不用。
        pawns = selected.GeneratePawns(parms, errorOnZeroResults: false).ToList();
        return pawns.Count > 0;
    }

    private static bool IsAllowed(PawnGenOption option)
    {
        RaceProperties race = option?.kind?.race?.race;
        return race != null && race.IsMechanoid
            && (race.mechWeightClass == MechWeightClassDefOf.Light
                || race.mechWeightClass == MechWeightClassDefOf.Medium);
    }
}
