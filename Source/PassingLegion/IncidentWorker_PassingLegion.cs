using System.Collections.Generic;
using RimWorld;
using Verse;
using xyzf.GD5ME.PassingGroups;

namespace xyzf.GD5ME.PassingLegion;

public sealed class IncidentWorker_PassingLegion : IncidentWorker_PassingGroup<LordJob_PassingLegion>
{
    internal const string IncidentDefName = "GD5ME_PassingLegion";
    internal const string CommanderKindName = "Mech_march";
    private const int AdvancedComponents = 15;
    private const int Gold = 100;
    private const int Plasteel = 150;

    protected override float RequiredWealth => 1000000f;

    private static bool GetKinds(out PawnKindDef commander, out PawnKindDef escort)
    {
        commander = DefDatabase<PawnKindDef>.GetNamedSilentFail(CommanderKindName);
        escort = DefDatabase<PawnKindDef>.GetNamedSilentFail("QCWF_ConstructionLegionHermitCrab");
        return commander != null && escort != null;
    }

    protected override bool CanEnter(Map map, Faction hive) =>
        GetKinds(out _, out _) && PassingLegionRoute.HasRoute(map);

    protected override string Enter(IncidentParms parms, Map map, Faction hive)
    {
        if (!GetKinds(out PawnKindDef commander, out PawnKindDef escort))
            return "缺少守御军团或集群特供盾蟹的定义。";
        if (!PassingLegionRoute.TryFind(map, out IntVec3 entry, out IntVec3 exit, out IntVec3[] escortCells))
            return NoRoute;

        List<PawnKindDef> kinds = new(escortCells.Length + 1) { commander };
        for (int i = 0; i < escortCells.Length; i++)
            kinds.Add(escort);
        return SpawnGroup(parms, map, hive, kinds, entry, exit, escortCells, new LordJob_PassingLegion(exit));
    }

    protected override string PreparePawn(Pawn pawn, int index)
    {
        ThingOwner inventory = pawn.inventory?.innerContainer;
        if (inventory != null && (index == 0 ? TryLoadCommander(pawn, inventory) : TryLoadEscort(pawn, inventory)))
            return null;

        return $"未能按负重给{pawn.LabelShort}装入物资。";
    }

    private static bool TryLoadCommander(Pawn pawn, ThingOwner inventory) =>
        PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.ComponentSpacer, AdvancedComponents)
        && PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.Gold, Gold)
        && PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.Plasteel, Plasteel)
        && MassUtility.GearAndInventoryMass(pawn) <= MassUtility.Capacity(pawn);

    private static bool TryLoadEscort(Pawn pawn, ThingOwner inventory)
    {
        double capacity = MassUtility.Capacity(pawn);
        int steelCount = PassingGroupSupplies.CountThatFits(ThingDefOf.Steel,
            capacity - MassUtility.GearAndInventoryMass(pawn));
        return steelCount > 0 && PassingGroupSupplies.TryAddStacks(inventory, ThingDefOf.Steel, steelCount)
            && MassUtility.GearAndInventoryMass(pawn) <= capacity;
    }
}
