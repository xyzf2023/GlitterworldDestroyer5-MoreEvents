using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

[DefOf]
public static class MechBurrowDefOf
{
    public static ThingDef GD5ME_MechBurrow;
    public static ThingDef GD5ME_MechBurrowSpawner;

    static MechBurrowDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(MechBurrowDefOf));
    }
}
