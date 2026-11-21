using System.Collections.Generic;
using GD3;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.SoulReturn;

[StaticConstructorOnStartup]
internal static class SoulReturnCorpseSetup
{
    static SoulReturnCorpseSetup()
    {
        // 尸体定义由游戏从种族派生，只给需要接入任务按钮的尸体添加组件。
        ThingDef scyther = GDDefOf.Mech_BlackScyther?.race?.race?.corpseDef;
        ThingDef lancer = GDDefOf.Mech_BlackLancer?.race?.race?.corpseDef;
        var properties = new CompProperties(typeof(CompSoulReturnCorpse));
        scyther?.comps.Add(properties);
        if (lancer != scyther)
            lancer?.comps.Add(properties);
    }
}

public sealed class CompSoulReturnCorpse : ThingComp
{
    public override IEnumerable<Gizmo> CompGetGizmosExtra() => QuestUtility.GetQuestRelatedGizmos(parent);

}
