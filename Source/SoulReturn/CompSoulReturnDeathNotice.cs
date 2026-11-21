using GD3;
using Verse;

namespace xyzf.GD5ME.SoulReturn;

public sealed class CompProperties_SoulReturnDeathNotice : CompProperties
{
    public CompProperties_SoulReturnDeathNotice()
    {
        compClass = typeof(CompSoulReturnDeathNotice);
    }
}

public sealed class CompSoulReturnDeathNotice : ThingComp
{
    public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
    {
        if (prevMap != null && parent is Pawn { Dead: true, Faction: { } faction } && faction.def == GDDefOf.BlackMechanoid)
            SoulReturnOffers.NotifyBlackMechDeath(prevMap);
    }
}
