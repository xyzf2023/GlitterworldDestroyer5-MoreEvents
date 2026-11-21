using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

[DefOf]
public static class ChameleonRaidDefOf
{
    internal const string FusionPackageId = "jixuanming.mechfusion.onepointsix";

    [MayRequire(FusionPackageId)]
    public static PawnKindDef Mech_Chameleon;

    [MayRequire(FusionPackageId)]
    public static IncidentDef GD5ME_ChameleonRaid;

    [MayRequire(FusionPackageId)]
    public static HediffDef GD5ME_ChameleonDisguise;

    static ChameleonRaidDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ChameleonRaidDefOf));
    }
}
