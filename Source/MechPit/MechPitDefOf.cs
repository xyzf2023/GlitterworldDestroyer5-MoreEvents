using RimWorld;
using Verse;
using Verse.AI;

namespace xyzf.GD5ME.MechPit;

[DefOf]
public static class MechPitDefOf
{
    [MayRequire("qiuci.GD5.Expansion")]
    public static ThingDef GD5ME_MechTunnel;

    [MayRequire("qiuci.GD5.Expansion")]
    public static ThingDef GD5ME_MechTunnelSpawner;

    [MayRequire("qiuci.GD5.Expansion")]
    public static ThingDef GD5ME_MechTunnelFlyer;

    [MayRequire("qiuci.GD5.Expansion")]
    public static DutyDef GD5ME_MechTunnelAssault;

    [MayRequire("qiuci.GD5.Expansion")]
    public static JobDef GD5ME_DiscardIntoMechTunnel;

    [MayRequire("qiuci.GD5.Expansion")]
    public static PawnKindDef Mech_tyrant;

    static MechPitDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(MechPitDefOf));
    }
}
