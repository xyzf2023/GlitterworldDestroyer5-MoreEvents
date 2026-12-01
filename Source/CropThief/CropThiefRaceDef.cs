using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CropThief;

public sealed class CropThiefRaceDef : ThingDef
{
    public override void PostLoad()
    {
        // 事件个体在地面采收；飞行只通过闪融的进出场载具表现。
        // 移除受控机械体组件，避免事件型号进入原版剧本的开局机械体池。
        comps.RemoveAll(properties => properties is CompProperties_OverseerSubject || properties.compClass.FullName is
            "MechFusion.CompSeedreaperFlight" or "MechFusion.CompSeedreaperGroundCrush"
            or "MechFusion.CompSeedreaperDevour" or "MechFusion.CompSeedreaperWeather"
            or "MechFusion.CompSeedreaperEcocideRun");
        base.PostLoad();
    }
}

[StaticConstructorOnStartup]
internal static class CropThiefBombing
{
    static CropThiefBombing()
    {
        // 闪融在轰炸组件首次生成时配发弹药。保留装货和掉落，仅跳过此个体的自主轰炸。
        ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail("GD5ME_CropThiefSeedreaper");
        var bombing = race?.comps.Find(properties => properties.compClass.FullName == "MechFusion.CompSeedreaperBombingRun");
        if (bombing != null)
            HarmonyHelper.Patch(bombing.compClass.GetMethod(nameof(ThingComp.CompTick), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly),
                prefix: typeof(CropThiefBombing).GetMethod(nameof(AllowBombing), BindingFlags.Static | BindingFlags.NonPublic));
    }

    private static bool AllowBombing(ThingComp __instance) => __instance.parent.def is not CropThiefRaceDef;
}
