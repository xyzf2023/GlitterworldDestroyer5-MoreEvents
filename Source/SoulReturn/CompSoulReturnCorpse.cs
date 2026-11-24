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
        var properties = new CompProperties(typeof(CompSoulReturnCorpse));
        GDDefOf.Mech_BlackScyther.race.race.corpseDef.comps.Add(properties);
        GDDefOf.Mech_BlackLancer.race.race.corpseDef.comps.Add(properties);
    }
}

public sealed class CompSoulReturnCorpse : ThingComp
{
    public override IEnumerable<Gizmo> CompGetGizmosExtra() => QuestUtility.GetQuestRelatedGizmos(parent);

}
