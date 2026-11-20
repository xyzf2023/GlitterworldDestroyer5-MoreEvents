using System.Collections.Generic;
using RimWorld;
using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.ConstructionCrew;

public sealed class IncidentWorker_ConstructionCrew : IncidentWorker_PassingGroup<LordJob_ConstructionCrew>
{
    internal const string IncidentDefName = "GD5ME_MechConstructionCrew";
    internal const string BuilderKindName = "Mech_Constructoid";
    internal const float MinimumWealth = 500000f;
    internal const int EngineeringMemberCount = 5;
    protected override float RequiredWealth => MinimumWealth;

    private static bool GetWorkers(out PawnKindDef termite, out PawnKindDef builder)
    {
        termite = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Termite_Breach");
        builder = DefDatabase<PawnKindDef>.GetNamedSilentFail(BuilderKindName);
        return termite != null && builder != null;
    }

    // 首台白蚁占入口格，另外四台工程机和至少一名护卫需要各自的出生格。
    protected override bool CanEnter(Map map, Faction hive) => GetWorkers(out _, out _)
        && ConstructionCrewRoster.HasGuards(map, hive) && ConstructionCrewRoute.HasRoute(map, EngineeringMemberCount);

    protected override string Enter(IncidentParms parms, Map map, Faction hive)
    {
        if (!GetWorkers(out PawnKindDef termite, out PawnKindDef builder))
            return "缺少机械白蚁或建筑机的定义。";
        string failure = ConstructionCrewRoster.ChooseGuards(map, hive, out List<PawnKindDef> guards);
        if (failure != null)
            return failure;

        List<PawnKindDef> kinds = [termite, termite, builder, builder, builder, .. guards];
        if (!ConstructionCrewRoute.TryFind(map, kinds.Count - 1, out IntVec3 entry, out IntVec3 exit, out IntVec3[] cells))
            return NoRoute;
        return SpawnGroup(parms, map, hive, kinds, entry, exit, cells, new LordJob_ConstructionCrew(exit));
    }

    protected override string PreparePawn(Pawn pawn, int index)
    {
        if (index < EngineeringMemberCount && !ConstructionCrewRoster.TryGiveMaterials(pawn))
            return $"未能按负重给{pawn.LabelShort}装入建筑材料。";
        return null;
    }
}
