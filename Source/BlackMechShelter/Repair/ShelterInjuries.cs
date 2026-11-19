using System.Collections.Generic;
using System.Linq;
using Verse;

namespace xyzf.GD5ME.BlackMechShelter;

public static class ShelterInjuries
{
    public static bool Apply(Pawn pawn)
    {
        if (pawn?.health?.hediffSet == null || pawn.Dead || pawn.Downed)
            return false;

        HediffSet set = pawn.health.hediffSet;
        List<BodyPartRecord> parts = set.GetNotMissingParts().Where(p => p.coverageAbs > 0f).ToList();
        int desiredCount = Rand.RangeInclusive(6, 10);
        bool allowPartLoss = Rand.Chance(0.25f);
        int applied = 0;
        // 按部位受击面积抽取，每处最多尝试一次，以免同部位的同类伤口合并。
        while (applied < desiredCount && parts.TryRandomElementByWeight(p => p.coverageAbs, out BodyPartRecord part))
        {
            parts.Remove(part);
            if (set.PartIsMissing(part))
                continue;
            DamageDef damage = HealthUtility.RandomViolenceDamageType();
            HediffDef def = HealthUtility.GetHediffDefFromDamage(damage, pawn, part);
            if (def == null || HediffMaker.MakeHediff(def, pawn, part) is not Hediff_Injury injury)
                continue;

            float maxHealth = part.def.GetMaxHealth(pawn);
            // 整个部位受损时其子部位也会消失，按原版标准保护躯干和带有生命标签的部位树。
            bool destroyPart = allowPartLoss && !part.IsCorePart && part.def.destroyableByDamage
                && !part.GetPartAndAllChildParts().Any(p => p.def.tags.Any(tag => tag.vital));
            float severity = destroyPart ? maxHealth
                : System.MathF.Min(maxHealth * Rand.Range(0.5f, 0.85f), set.GetPartHealth(part) - 1.5f);
            if (severity < maxHealth * 0.5f)
                continue;

            injury.Severity = severity;
            if (pawn.health.WouldDieAfterAddingHediff(injury) || pawn.health.WouldBeDownedAfterAddingHediff(injury))
                continue;

            pawn.health.AddHediff(injury, part);
            if (pawn.Dead || pawn.Downed)
                return false;
            if (set.PartIsMissing(part))
                allowPartLoss = false;
            applied++;
        }
        return applied > 0;
    }
}
