using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

public sealed class CompProperties_MechCorpseOnDeconstruct : CompProperties
{
    public PawnKindDef pawnKind;

    public CompProperties_MechCorpseOnDeconstruct()
    {
        compClass = typeof(CompMechCorpseOnDeconstruct);
    }
}

public sealed class CompMechCorpseOnDeconstruct : ThingComp
{
    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        if (mode != DestroyMode.Deconstruct || previousMap == null)
            return;

        PawnKindDef kind = ((CompProperties_MechCorpseOnDeconstruct)props).pawnKind;
        Corpse corpse = CrashedClusterCorpses.Generate(kind, previousMap);
        if (corpse == null)
        {
            Log.Error($"[GD5ME]拆解 {parent} 时未能生成 {kind} 的尸体。");
            return;
        }

        // 原版已经放下拆解材料，在舱体原位或附近的空格放置尸体。
        if (GenPlace.TryPlaceThing(corpse, parent.Position, previousMap, ThingPlaceMode.Near))
            corpse.SetForbidden(true);
        else
        {
            Log.Warning($"[GD5ME]拆解 {parent} 后无法在 {parent.Position} 附近放置 {kind} 的尸体。");
            corpse.Destroy();
        }
    }
}
