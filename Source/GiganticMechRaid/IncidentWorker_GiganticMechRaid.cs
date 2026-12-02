using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.GiganticMechRaid;

public sealed class IncidentWorker_GiganticMechRaid : IncidentWorker_RaidEnemy
{
    internal const string DefName = "GD5ME_GiganticMechRaid";

    protected override bool CanFireNowSub(IncidentParms parms) =>
        TryPrepareRaid(parms.ShallowCopy(), select: false);

    protected override bool TryExecuteWorker(IncidentParms parms) => base.TryExecuteWorker(parms.ShallowCopy());

    private bool TryPrepareRaid(IncidentParms raid, bool select)
    {
        bool debug = Prefs.DevMode && raid is DebugIncidentParms;
        if (raid.target is not Map { Disposed: false } map || !map.Tile.Valid || (!debug && !map.IsPlayerHome)
            || !MoreEventsMod.GiganticMechRaid.HasAvailableCandidates()
            || Faction.OfMechanoids is not { } faction || (raid.faction != null && raid.faction != faction)
            || faction.def.raidsForbidden || faction.def.pawnGroupMakers.NullOrEmpty())
            return false;

        raid.faction = faction;
        raid.pawnGroupKind = PawnGroupKindDefOf.Combat;
        raid.pawnKind = null;
        raid.pawnGroups = null;
        raid.raidStrategy = null;
        raid.raidArrivalMode = null;
        raid.spawnCenter = IntVec3.Invalid;
        if (raid.points < 0f)
            raid.points = StorytellerUtility.DefaultThreatPointsNow(map);
        if (!float.IsFinite(raid.points) || raid.points <= 0f || !FactionCanBeGroupSource(faction, raid, desperate: debug)
            || (!debug && (raid.points < faction.def.MinPointsToGeneratePawnGroup(raid.pawnGroupKind)
                || faction.def.RaidCommonalityFromPoints(raid.points) <= 0f)))
            return false;

        // 叙事点数决定策略资格，强度倍率只改变随后生成的普通机械族队伍。
        float groupPoints = raid.points * MoreEventsMod.RaidStrength.giganticMechRaid;
        if (!float.IsFinite(groupPoints) || groupPoints <= 0f
            || !StandardMechRaidGroups.TrySelectStrategy(raid, select, groupPoints))
            return false;

        raid.points = groupPoints;
        return true;
    }

    internal bool TryGenerateGroup(IncidentParms raid, out List<Pawn> arrivals, bool preview)
    {
        arrivals = null;
        if (!TryPrepareRaid(raid, select: true))
            return false;

        ResolveRaidAgeRestriction(raid);
        float lootPoints = raid.points;
        Map map = (Map)raid.target;
        if (!preview && !TryResolveEntry(raid, map))
            return false;

        raid.points = AdjustedRaidPoints(raid.points, raid.raidArrivalMode, raid.raidStrategy,
            raid.faction, raid.pawnGroupKind, map, raid.raidAgeRestriction);
        PawnGroupMakerParms group = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(raid.pawnGroupKind, raid);
        List<Pawn> pawns = new();
        Pawn leader;
        bool ready = false;
        try
        {
            pawns.AddRange(PawnGroupMakerUtility.GeneratePawns(group));
            if (pawns.Count == 0 || (!preview && !HasRoomForRaid(raid, map, pawns.Count + 1)))
                return false;

            PawnKindDef kind = MoreEventsMod.GiganticMechRaid.RandomAvailableCandidate();
            if (kind == null)
                return false;
            leader = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, raid.faction,
                tile: map.Tile, forceGenerateNewPawn: true));
            if (leader == null)
                return false;
            // 分组、空投和延迟入场都接收同一份名单，极巨机体不占普通编组预算。
            pawns.Insert(0, leader);
            ready = true;
        }
        finally
        {
            if (!ready)
                DiscardUndeployed(pawns);
        }

        arrivals = pawns;
        if (!preview)
        {
            arrivals = new List<Pawn>(pawns);
            raid.raidArrivalMode.Worker.Arrive(arrivals, raid);
            // 分散步行在没有入口时会截短名单，只给实际入场的机体编队。
            if (arrivals.Count < pawns.Count)
            {
                pawns.RemoveAll(arrivals.Contains);
                DiscardUndeployed(pawns);
            }
            if (!arrivals.Contains(leader))
                return false;
        }

        raid.pawnCount = arrivals.Count;
        PostProcessSpawnedPawns(raid, arrivals);
        if (preview)
        {
            raid.target.StoryState.lastRaidFaction = raid.faction;
            return true;
        }
        GenerateRaidLoot(raid, lootPoints, arrivals);
        raid.customLetterLabel = def.letterLabel;
        raid.customLetterText = "{BASETEXT}\n\n" + def.letterText.Formatted(leader.kindDef.LabelCap.Named("MECH"));
        raid.customLetterDef = def.letterDef;
        return true;
    }

    private static bool TryResolveEntry(IncidentParms raid, Map map)
    {
        if (!raid.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(raid))
            return false;
        // 中心空投可回退到边缘空投，分组和分散入场则会在投放队伍时才逐个选点。
        return raid.raidArrivalMode.Worker switch
        {
            PawnsArrivalModeWorker_CenterDrop or PawnsArrivalModeWorker_EdgeDrop => raid.spawnCenter.InBounds(map)
                && DropCellFinder.TryFindDropSpotNear(raid.spawnCenter, map, out _, allowFogged: true, canRoofPunch: true),
            PawnsArrivalModeWorker_EdgeDropGroups or PawnsArrivalModeWorker_RandomDrop =>
                map.AllCells.Any(cell => DropCellFinder.IsGoodDropSpot(cell, map, allowFogged: false, canRoofPunch: true)),
            PawnsArrivalModeWorker_EdgeWalkInGroups or PawnsArrivalModeWorker_EdgeWalkInDistributed =>
                RCellFinder.TryFindRandomPawnEntryCell(out _, map, CellFinder.EdgeRoadChance_Hostile),
            _ => true
        };
    }

    private static bool HasRoomForRaid(IncidentParms raid, Map map, int count)
    {
        // 原版水面突袭为每台机械族消耗一个水格，选中的水域只保证至少有 51 格。
        if (raid.raidArrivalMode.Worker is not PawnsArrivalModeWorker_EmergeFromWater || count <= 51)
            return true;
        int available = 0;
        map.floodFiller.FloodFill(raid.spawnCenter,
            cell => cell.GetTerrain(map).IsWater && cell.Walkable(map) && cell.InHorDistOf(raid.spawnCenter, 30f),
            cell => { available++; }, maxCellsToProcess: count);
        return available == count;
    }

    private static void DiscardUndeployed(List<Pawn> pawns)
    {
        foreach (Pawn pawn in pawns)
            if (!pawn.Discarded && !Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
    }
}

// 原版组队方法不可重写。只替换本事件的编组，沿用敌袭的分组来信、作战任务、降速和袭击记录。
[StaticConstructorOnStartup]
internal static class GiganticMechRaidGeneration
{
    static GiganticMechRaidGeneration()
    {
        if (DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_GiganticMechRaid.DefName) != null)
            HarmonyHelper.Patch(typeof(IncidentWorker_Raid).GetMethod(nameof(IncidentWorker_Raid.TryGenerateRaidInfo)),
                prefix: typeof(GiganticMechRaidGeneration).GetMethod(nameof(GenerateGroup), BindingFlags.NonPublic | BindingFlags.Static));
    }

    private static bool GenerateGroup(IncidentWorker_Raid __instance, IncidentParms parms,
        ref List<Pawn> pawns, bool debugTest, ref bool __result)
    {
        if (__instance is not IncidentWorker_GiganticMechRaid worker)
            return true;
        __result = worker.TryGenerateGroup(parms, out pawns, debugTest);
        return false;
    }
}
