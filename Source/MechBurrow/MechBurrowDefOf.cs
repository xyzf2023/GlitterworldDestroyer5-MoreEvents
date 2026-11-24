using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

[DefOf]
public static class MechBurrowDefOf
{
    public static ThingDef GD5ME_MechBurrow;
    public static ThingDef GD5ME_MechBurrowSpawner;
    public static EffecterDef EmergencePointSustained2X2;

    [MayRequireBiotech]
    public static PawnKindDef Mech_Tunneler;

    static MechBurrowDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(MechBurrowDefOf));
    }
}
