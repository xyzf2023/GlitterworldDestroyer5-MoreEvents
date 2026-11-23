using RimWorld;
using Verse;

namespace xyzf.GD5ME.QuestOffers;

internal static class QuestOfferCooldown
{
    internal static bool IsActive(string defName, int lastOfferTick) => lastOfferTick >= 0 &&
        Find.TickManager.TicksGame - lastOfferTick < MoreEventsMod.GetCooldownDays(defName) * GenDate.TicksPerDay;
}
