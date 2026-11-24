using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandInjuries
{
    internal static bool ApplyStandingDamage(Pawn pawn, FloatRange damage)
    {
        if (pawn?.health == null || pawn.Dead || pawn.Downed)
            return false;

        Pawn_HealthTracker health = pawn.health;
        HediffSet set = health.hediffSet;
        ThingWithComps weapon = pawn.equipment?.Primary;
        if (damage.max == 0f)
            return CanFight(pawn, weapon);

        float targetHealth = 1f - Rand.Range(damage.min + 0.005f, damage.max - 0.005f);
        float capacity = 75f * pawn.HealthScale;
        List<BodyPartRecord> normalParts = new();
        List<BodyPartRecord> protectedParts = new();
        foreach (BodyPartRecord part in set.GetNotMissingParts())
        {
            if (part.coverageAbs <= 0f)
                continue;
            if (IsProtectedPart(pawn, part))
                protectedParts.Add(part);
            else
                normalParts.Add(part);
        }
        normalParts.Shuffle();
        protectedParts.Shuffle();

        // 普通部位不足以达到伤势范围时，才使用仍可保留过半耐久的感知核心或攻击部位。
        ApplyToParts(pawn, weapon, targetHealth, capacity, normalParts, reserved: 0.15f);
        if (health.summaryHealth.SummaryHealthPercent > targetHealth + 0.002f)
            ApplyToParts(pawn, weapon, targetHealth, capacity, protectedParts, reserved: 0.55f);

        float actualDamage = 1f - health.summaryHealth.SummaryHealthPercent;
        if (actualDamage >= damage.min - 0.001f && actualDamage <= damage.max + 0.001f && CanFight(pawn, weapon))
            return true;

        Log.WarningOnce($"[GD5ME] 背水一战未能为 {pawn.kindDef.defName} 预置预期伤势。"
            + $"目标受损 {damage.min:P0} 至 {damage.max:P0}，实际受损 {actualDamage:P0}。",
            Gen.HashCombineInt(pawn.kindDef.shortHash, 467889));
        return false;
    }

    private static void ApplyToParts(Pawn pawn, ThingWithComps weapon, float targetHealth, float capacity,
        List<BodyPartRecord> parts, float reserved)
    {
        Pawn_HealthTracker health = pawn.health;
        HediffSet set = health.hediffSet;
        for (int i = 0; i < parts.Count; i++)
        {
            float currentHealth = health.summaryHealth.SummaryHealthPercent;
            if (currentHealth <= targetHealth + 0.002f)
                break;

            BodyPartRecord part = parts[i];
            // 原版综合健康度将每处伤口的影响相乘。扣去部位要保留的耐久，再计算剩余差值。
            float available = set.GetPartHealth(part) - Math.Max(1.5f, part.def.GetMaxHealth(pawn) * reserved);
            float severity = Math.Min(available, capacity * (1f - targetHealth / currentHealth));
            if (severity < 0.25f || MakeInjury(pawn, part) is not Hediff_Injury injury)
                continue;

            bool accepted = false;
            // 在外层单次加入/移除模拟伤口，重试降低伤害时无需每轮重复增删与双次 DirtyCache。
            set.hediffs.Add(injury);
            try
            {
                for (int attempt = 0; attempt < 4 && severity >= 0.25f; attempt++)
                {
                    injury.Severity = severity;
                    set.DirtyCache();
                    if (!health.ShouldBeDowned() && !health.ShouldBeDead() && CanFight(pawn, weapon))
                    {
                        accepted = true;
                        break;
                    }
                    severity *= 0.5f;
                }
            }
            finally
            {
                set.hediffs.Remove(injury);
                set.DirtyCache();
            }

            if (accepted)
                health.AddHediff(injury, part);
        }
    }

    private static bool IsProtectedPart(Pawn pawn, BodyPartRecord part)
    {
        List<BodyPartTagDef> tags = part.def.tags;
        if (tags.Contains(BodyPartTagDefOf.ConsciousnessSource) || tags.Contains(BodyPartTagDefOf.SightSource))
            return true;

        List<Tool> tools = pawn.def.tools;
        if (tools == null)
            return false;
        for (int i = 0; i < tools.Count; i++)
        {
            Tool tool = tools[i];
            if (tool.alwaysTreatAsWeapon && tool.linkedBodyPartsGroup != null && part.groups.Contains(tool.linkedBodyPartsGroup))
                return true;
        }
        return false;
    }

    private static bool CanFight(Pawn pawn, ThingWithComps weapon)
    {
        if (pawn.Dead || pawn.Downed)
            return false;

        if (weapon != null)
        {
            return pawn.equipment.Primary == weapon
                && pawn.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation) >= 0.25f
                && pawn.equipment.PrimaryEq?.PrimaryVerb?.IsStillUsableBy(pawn) == true;
        }

        List<Verb> verbs = pawn.VerbTracker.AllVerbs;
        for (int i = 0; i < verbs.Count; i++)
        {
            Verb verb = verbs[i];
            if (!verb.IsMeleeAttack && verb.verbProps.range > 0f && verb.IsStillUsableBy(pawn))
                return true;
        }

        List<ThingComp> comps = pawn.AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            if (comps[i] is CompTurretGun { gun: not null } turret && !turret.TurretDestroyed)
                return true;
        }

        return pawn.kindDef.canMeleeAttack && pawn.meleeVerbs.GetUpdatedAvailableVerbsList(terrainTools: false).Count != 0;
    }

    internal static bool TryDown(Pawn pawn)
    {
        if (pawn.kindDef.forceDeathOnDowned || pawn.Dead)
            return false;
        if (pawn.Downed)
            return true;

        Pawn_HealthTracker health = pawn.health;
        HediffSet set = health.hediffSet;
        BodyPartRecord brain = set.GetBrain();
        if (brain?.coverageAbs > 0f && MakeInjury(pawn, brain) is Hediff_Injury injury)
        {
            // 深度损伤处理核心使机体失去行动能力。预判实际死伤状态以兼容独立的机体逻辑。
            float partHealth = set.GetPartHealth(brain);
            for (float ratio = 0.76f; ratio <= 0.97f; ratio += 0.05f)
            {
                injury.Severity = Math.Min(partHealth - 0.75f, partHealth * ratio);
                if (injury.Severity >= 0.5f && health.WouldBeDownedAfterAddingHediff(injury)
                    && !health.WouldDieAfterAddingHediff(injury))
                {
                    // 原版敌对机体受暴力伤击倒时通常直接死亡，只为预置倒地这一处伤口禁用概率。
                    float deathChance = health.overrideDeathOnDownedChance;
                    health.overrideDeathOnDownedChance = 0f;
                    try
                    {
                        health.AddHediff(injury, brain);
                    }
                    finally
                    {
                        health.overrideDeathOnDownedChance = deathChance;
                    }
                    return pawn.Downed && !pawn.Dead;
                }
            }
        }
        return false;
    }

    internal static void MakeCorpse(Pawn pawn)
    {
        if (pawn.Dead)
            return;

        BodyPartRecord core = pawn.RaceProps.body.corePart;
        if (MakeInjury(pawn, core) is Hediff_Injury injury)
        {
            injury.Severity = Math.Min(pawn.health.hediffSet.GetPartHealth(core) - 1.5f,
                core.def.GetMaxHealth(pawn) * Rand.Range(0.65f, 0.90f));
            if (injury.Severity >= 0.5f && !pawn.health.WouldDieAfterAddingHediff(injury)
                && !pawn.health.WouldBeDownedAfterAddingHediff(injury))
            {
                pawn.health.AddHediff(injury, core);
            }
        }

        // 沿用原版布景尸体的生成路径，不结算交战死亡、首领击杀或自爆。
        pawn.health.SetDead();
        pawn.MakeCorpse(null, null);
        Find.WorldPawns.PassToWorld(pawn);
    }

    private static Hediff_Injury MakeInjury(Pawn pawn, BodyPartRecord part)
    {
        DamageDef damage = HealthUtility.RandomViolenceDamageType();
        HediffDef hediff = HealthUtility.GetHediffDefFromDamage(damage, pawn, part);
        return hediff == null ? null : HediffMaker.MakeHediff(hediff, pawn, part) as Hediff_Injury;
    }
}
