using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

public sealed class LastStandCombatGroupsDef : Def
{
    public List<PawnGroupMaker> groups;
    public PawnGroupMaker fireSupportGroup;
}

internal static partial class LastStandForces
{
    // 开场需要两个交战目标、一台倒地者和一具尸体；首援可能接替开场的交战目标。
    private static readonly (int GroupCount, float GroupPoints, int MinimumRosterSize)[] Waves =
        [(1, 3000f, 4), (2, 5000f, 2), (2, 6000f, 1), (2, 10000f, 1)];
    private const int FireSupportTeam = 1;

    // 仅用于原版购兵接口，不注册为可由叙事者抽取的袭击策略。
    private static readonly RaidStrategyDef PurchaseRules = new() { workerClass = typeof(LastStandRosterStrategy) };
    private static readonly RaidStrategyDef FinalPurchaseRules = new() { workerClass = typeof(LastStandRosterStrategy) };
    private static readonly Dictionary<PawnKindDef, bool> SupportedKindCache = new();
    private static LastStandCombatGroupsDef cachedCombatGroups;

    private static LastStandCombatGroupsDef CombatGroups =>
        cachedCombatGroups ??= DefDatabase<LastStandCombatGroupsDef>.GetNamedSilentFail("GD5ME_LastStandCombatGroups");

    internal static int FinalWave => Waves.Length - 1;
    internal const int TotalGroupCount = 7;

    internal static int GroupCount(int wave) => Waves[wave].GroupCount;
    internal static float GroupPoints(int wave) => Waves[wave].GroupPoints;

    internal static bool CanGenerate(Faction faction)
    {
        if (faction is not { deactivated: false } || CombatGroups is not { } config)
            return false;

        for (int wave = 0; wave < Waves.Length; wave++)
        {
            PawnGroupMakerParms parms = CombatParms(faction, wave);
            if (!AvailableGroups(config, parms, wave, 0).Any() ||
                (wave == FinalWave && !AvailableGroups(config, parms, wave, FireSupportTeam).Any()))
                return false;
        }
        return true;
    }

    internal static List<PawnKindDef> MakeRoster(Faction faction, int seed, int wave, int team)
    {
        if (faction is not { deactivated: false } || wave < 0 || wave >= Waves.Length ||
            team < 0 || team >= GroupCount(wave) || CombatGroups is not { } config)
            return [];

        // 保存实际购兵结果，避免首领保留状态变化影响同一任务的编成。
        Rand.PushState(Gen.HashCombineInt(seed, wave, team, 0));
        try
        {
            PawnGroupMakerParms parms = CombatParms(faction, wave);
            List<PawnGroupMaker> groups = AvailableGroups(config, parms, wave, team).ToList();
            int minimum = Waves[wave].MinimumRosterSize;
            int attempts = minimum > 1 ? 4 : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (!groups.TryRandomElementByWeight(group => group.commonality, out PawnGroupMaker maker))
                    return [];
                List<PawnKindDef> roster = maker.GeneratePawnKindsExample(parms).ToList();
                if (roster.Count >= minimum)
                    return roster;
            }
            return [];
        }
        finally
        {
            Rand.PopState();
        }
    }

    internal static bool IsBoss(PawnKindDef kind) => kind != null && (kind.isBoss || kind.factionLeader);

    private static PawnGroupMakerParms CombatParms(Faction faction, int wave) => new()
    {
        faction = faction,
        groupKind = PawnGroupKindDefOf.Combat,
        points = GroupPoints(wave),
        raidStrategy = wave == FinalWave ? FinalPurchaseRules : PurchaseRules
    };

    private static IEnumerable<PawnGroupMaker> AvailableGroups(LastStandCombatGroupsDef config,
        PawnGroupMakerParms parms, int wave, int team)
    {
        IEnumerable<PawnGroupMaker> groups = wave == FinalWave && team == FireSupportTeam
            ? [config.fireSupportGroup]
            : config.groups ?? [];
        return groups.Where(group => group != null && group.kindDef == parms.groupKind &&
            group.commonality > 0f && group.CanGenerateFrom(parms));
    }

    private static bool IsSupportedSource(ModContentPack pack) => pack?.IsOfficialMod == true ||
        string.Equals(pack?.PackageIdPlayerFacing, "fxz.glitterworlddestroyer.mk5", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(pack?.PackageIdPlayerFacing, "qiuci.gd5.expansion", StringComparison.OrdinalIgnoreCase);

    private static bool IsSupportedKind(PawnKindDef kind)
    {
        if (kind == null)
            return false;
        if (!SupportedKindCache.TryGetValue(kind, out bool supported))
        {
            supported = kind.race?.race is { IsMechanoid: true, corpseDef: not null } && kind.combatPower > 0f &&
                IsSupportedSource(kind.modContentPack) && IsSupportedSource(kind.race.modContentPack);
            SupportedKindCache[kind] = supported;
        }
        return supported;
    }

    public sealed class LastStandRosterStrategy : RaidStrategyWorker_ImmediateAttack
    {
        public override bool CanUsePawnGenOption(float pointsTotal, PawnGenOption option,
            List<PawnGenOptionWithXenotype> chosenGroups, Faction faction = null)
        {
            PawnKindDef kind = option.kind;
            if (!IsSupportedKind(kind))
                return false;
            if (!IsBoss(kind))
                return true;
            if (def != FinalPurchaseRules)
                return false;
            if (chosenGroups != null)
            {
                for (int i = 0; i < chosenGroups.Count; i++)
                {
                    if (IsBoss(chosenGroups[i].Option.kind))
                        return false;
                }
            }
            return true;
        }
    }
}
