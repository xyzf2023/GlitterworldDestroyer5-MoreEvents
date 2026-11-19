using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

[DefOf]
public static class CrashedClusterDefOf
{
    [MayRequireRoyalty]
    public static IncidentDef GD5ME_FailedMechClusterLanding;

    [MayRequireRoyalty]
    public static ThingDef GD5ME_CrashedClusterPod;

    [MayRequireRoyalty]
    public static ThingDef LargeMechCapsule;

    [MayRequireRoyalty]
    public static ThingDef GD5ME_DamagedLargeMechCapsule;

    [MayRequireRoyalty]
    public static ThingDef UnstablePowerCell;

    static CrashedClusterDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(CrashedClusterDefOf));
    }
}
