using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

internal static class MechBurrowPawnGroups
{
    internal const float PointsPerBurrow = 1000f;

    private static readonly Dictionary<FactionDef, PawnGroupMaker[]> FilteredGroupCache = new();

    private static PawnGroupMaker[] GetFilteredGroups(FactionDef factionDef)
    {
        if (FilteredGroupCache.TryGetValue(factionDef, out PawnGroupMaker[] cached))
            return cached;

        List<PawnGroupMaker> source = factionDef.pawnGroupMakers;
        if (source.NullOrEmpty())
        {
            cached = System.Array.Empty<PawnGroupMaker>();
            FilteredGroupCache[factionDef] = cached;
            return cached;
        }

        List<PawnGroupMaker> result = new();
        for (int i = 0; i < source.Count; i++)
        {
            PawnGroupMaker original = source[i];
            if (original.kindDef != PawnGroupKindDefOf.Combat || original.options == null)
                continue;

            List<PawnGenOption> filteredOptions = new();
            for (int j = 0; j < original.options.Count; j++)
            {
                PawnGenOption option = original.options[j];
                if (IsAllowed(option))
                    filteredOptions.Add(option);
            }
            if (filteredOptions.Count == 0)
                continue;

            // 只创建本事件的缓存只读编组，不修改派系共享的原版或其他模组定义。
            result.Add(new PawnGroupMaker
            {
                kindDef = original.kindDef,
                commonality = original.commonality,
                disallowedStrategies = original.disallowedStrategies,
                maxTotalPoints = original.maxTotalPoints,
                options = filteredOptions,
                traders = original.traders,
                carriers = original.carriers,
                guards = original.guards
            });
        }

        cached = result.ToArray();
        FilteredGroupCache[factionDef] = cached;
        return cached;
    }

    internal static List<PawnGroupMaker> GetEligibleGroups(PawnGroupMakerParms parms)
    {
        List<PawnGroupMaker> result = new();
        if (parms.faction == null)
            return result;

        PawnGroupMaker[] cached = GetFilteredGroups(parms.faction.def);
        for (int i = 0; i < cached.Length; i++)
        {
            if (cached[i].CanGenerateFrom(parms))
                result.Add(cached[i]);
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
