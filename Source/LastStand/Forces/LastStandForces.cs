using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LastStand;

internal static partial class LastStandForces
{
    internal static List<Pawn> MakeGroup(Map map, int seed, int wave, int team, int elapsedTicks,
        List<PawnKindDef> roster)
    {
        Faction faction = Faction.OfMechanoids;
        if (map == null || faction == null || faction.deactivated || roster.NullOrEmpty())
            return [];

        List<Pawn> pawns = new(roster.Count);
        bool complete = false;
        Rand.PushState(Gen.HashCombineInt(seed, wave, team, 1));
        try
        {
            foreach (PawnKindDef kind in roster)
            {
                if (kind == null)
                {
                    Log.Error($"[GD5ME] 背水一战第 {wave} 波第 {team + 1} 队缺少机体定义。");
                    return [];
                }

                Pawn pawn = GenerateRaider(map, kind, faction);
                if (pawn != null)
                    pawns.Add(pawn);
                if (pawn is not { Dead: false, Downed: false, Destroyed: false })
                {
                    Log.Error($"[GD5ME] 背水一战无法为机械巢编队生成可战斗的 {kind.defName}。");
                    return [];
                }
            }

            // 战损抽签独立于逐台生成过程中对随机数的消耗。
            Rand.Seed = Gen.HashCombineInt(seed, wave, team, 2);
            pawns.Shuffle();
            if (!ApplyLosses(pawns, wave, elapsedTicks))
                return [];
            if (pawns.Exists(pawn => pawn.Dead && pawn.Corpse is not { Destroyed: false }))
            {
                Log.Error($"[GD5ME] 背水一战第 {wave} 波第 {team + 1} 队未能生成完整的尸体。");
                return [];
            }

            complete = true;
            return pawns;
        }
        catch (Exception exception)
        {
            Log.Error($"[GD5ME] 背水一战第 {wave} 波第 {team + 1} 队生成失败。\n{exception}");
            return [];
        }
        finally
        {
            Rand.PopState();
            if (!complete)
            {
                foreach (Pawn pawn in pawns)
                {
                    if (pawn.Corpse is { Destroyed: false } corpse)
                        corpse.Destroy();
                    else if (!pawn.Destroyed)
                        pawn.Destroy();
                }
            }
        }
    }

    internal static bool PrepareDefender(Pawn pawn, int elapsedTicks, bool heavier)
    {
        int phase = Math.Clamp(elapsedTicks / LastStandQuestPart.WaveInterval, 0, 3);
        FloatRange damage = (phase, heavier) switch
        {
            (0, _) => new(0f, 0f),
            (1, false) => new(0.05f, 0.10f),
            (1, true) => new(0.10f, 0.20f),
            (2, false) => new(0.15f, 0.25f),
            (2, true) => new(0.25f, 0.35f),
            _ => new(0.35f, 0.50f)
        };
        return LastStandInjuries.ApplyStandingDamage(pawn, damage);
    }

    private static readonly Dictionary<PawnKindDef, bool> KindHasRangedWeaponTagCache = new();

    internal static Pawn GenerateRaider(Map map, PawnKindDef kind, Faction faction) =>
        PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction,
            tile: map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true));

    internal static bool IsMelee(Pawn pawn)
    {
        ThingDef weapon = pawn.equipment?.Primary?.def;
        if (weapon is { IsRangedWeapon: true })
            return false;

        List<VerbProperties> verbs = pawn.def.Verbs;
        for (int i = 0; i < verbs.Count; i++)
        {
            VerbProperties verb = verbs[i];
            if (!verb.IsMeleeAttack && verb.range > 0f)
                return false;
        }

        List<ThingComp> comps = pawn.AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            if (comps[i] is CompTurretGun turret && turret.gun?.def.IsRangedWeapon == true)
                return false;
        }

        if (weapon != null)
            return true;

        // 少数已损坏的机体没有主武器，按机种的武器选项还原其原来的位置并缓存查询结果。
        PawnKindDef kind = pawn.kindDef;
        if (!KindHasRangedWeaponTagCache.TryGetValue(kind, out bool hasRangedTag))
        {
            hasRangedTag = HasRangedWeaponForTags(kind.weaponTags);
            KindHasRangedWeaponTagCache[kind] = hasRangedTag;
        }
        return !hasRangedTag;
    }

    private static bool HasRangedWeaponForTags(List<string> tags)
    {
        if (tags.NullOrEmpty())
            return false;
        List<ThingDef> defs = DefDatabase<ThingDef>.AllDefsListForReading;
        for (int i = 0; i < defs.Count; i++)
        {
            ThingDef def = defs[i];
            if (!def.IsRangedWeapon || def.weaponTags.NullOrEmpty())
                continue;
            for (int t = 0; t < def.weaponTags.Count; t++)
            {
                if (tags.Contains(def.weaponTags[t]))
                    return true;
            }
        }
        return false;
    }

    private static bool ApplyLosses(List<Pawn> pawns, int wave, int elapsedTicks)
    {
        float elapsedWaves = Math.Max(0f, (float)elapsedTicks / LastStandQuestPart.WaveInterval);
        if (wave == 0)
            return ApplyInitialLosses(pawns, elapsedWaves);

        float delay = Math.Max(0f, elapsedWaves - wave);
        if (wave == FinalWave)
        {
            if (delay > 0f)
            {
                float injuryChance = 0.35f * Math.Min(delay, 1f);
                foreach (Pawn pawn in pawns)
                {
                    if (Rand.Chance(injuryChance) && IsMelee(pawn))
                        LastStandInjuries.ApplyStandingDamage(pawn, new FloatRange(0.05f, 0.15f));
                }
            }
            return true;
        }

        float progress = Math.Min(delay / 2f, 1f);
        bool firstWave = wave == 1;
        int deadCount = RoundCount(pawns.Count, (firstWave ? 0.16f : 0.04f) * progress);
        int downCount = RoundCount(pawns.Count, (firstWave ? 0.22f : 0.08f) * progress);
        float injuryChanceForActive = firstWave ? 0.70f + 0.15f * progress : 0.25f + 0.30f * progress;
        FloatRange activeDamage = firstWave
            ? new FloatRange(0.05f + 0.12f * progress, 0.15f + 0.65f * progress)
            : new FloatRange(0.03f + 0.05f * progress, 0.09f + 0.20f * progress);
        ApplyRankedLosses(pawns, deadCount, downCount, injuryChanceForActive, activeDamage);
        return true;
    }

    private static bool ApplyInitialLosses(List<Pawn> pawns, float elapsedWaves)
    {
        float progress = Math.Min(elapsedWaves / 3f, 1f);
        bool opening = elapsedWaves < 1f;
        int standCount = RoundCount(pawns.Count, 0.15f * (1f - progress));
        if (opening)
            standCount = Math.Max(standCount, Math.Min(2, pawns.Count));

        int deadCount = Math.Min(pawns.Count - standCount, RoundCount(pawns.Count, 0.60f + 0.40f * progress));
        if (opening)
            deadCount = Math.Min(deadCount, pawns.Count - standCount - 1);
        if (standCount > 0)
        {
            // 混编队至少保留一台轻型或中型机体，纯重型编成仍保持其原有兵种。
            KeepStanding(pawns, pawns.Count - 1, IsLightOrMedium);

            if (opening)
            {
                // 有近战机体时给开场交手保留一台，同时为黑衣静螳预留另一个活目标。
                if (!IsMelee(pawns[^1]) && pawns.Count > 1)
                    KeepStanding(pawns, pawns.Count - 2, IsMelee);
            }
        }

        // 先验证站立伤兵。特殊型号若无法在指定伤势下保持作战，就从同队换一台，不更换机种名单。
        FloatRange damage = new(0.35f + 0.20f * progress, 0.80f);
        List<Pawn> casualties = new(pawns);
        for (int i = casualties.Count - 1; i >= 0 && standCount > 0; i--)
        {
            if (LastStandInjuries.ApplyStandingDamage(casualties[i], damage))
            {
                casualties.RemoveAt(i);
                standCount--;
            }
        }
        if (standCount != 0)
        {
            Log.Error("[GD5ME] 初始编队中没有足够的机体能带指定伤势作战。");
            return false;
        }
        ApplyRankedLosses(casualties, deadCount, casualties.Count - deadCount, 0f, damage);
        return true;
    }

    private static bool IsLightOrMedium(Pawn pawn)
    {
        MechWeightClassDef weight = pawn.RaceProps.mechWeightClass;
        return weight == MechWeightClassDefOf.Light || weight == MechWeightClassDefOf.Medium;
    }

    private static void KeepStanding(List<Pawn> pawns, int index, Predicate<Pawn> match)
    {
        if (match(pawns[index]))
            return;

        int candidate = pawns.FindIndex(0, index, match);
        if (candidate < 0)
            return;

        (pawns[candidate], pawns[index]) = (pawns[index], pawns[candidate]);
    }

    private static void ApplyRankedLosses(List<Pawn> pawns, int deadCount, int downCount, float injuryChance,
        FloatRange activeDamage)
    {
        for (int index = 0; index < deadCount; index++)
            LastStandInjuries.MakeCorpse(pawns[index]);

        List<Pawn> cannotBeDowned = null;
        for (int index = deadCount; index < pawns.Count && downCount > 0; index++)
        {
            Pawn pawn = pawns[index];
            if (LastStandInjuries.TryDown(pawn))
                downCount--;
            else
                (cannotBeDowned ??= new()).Add(pawn);
        }

        // 特殊机体若无法倒地，先从其他机体补足。余下缺额记为死亡，保持战斗员总数。
        for (int index = 0; index < downCount && index < (cannotBeDowned?.Count ?? 0); index++)
            LastStandInjuries.MakeCorpse(cannotBeDowned[index]);

        if (injuryChance <= 0f)
            return;

        foreach (Pawn pawn in pawns)
        {
            if (!pawn.Dead && !pawn.Downed && Rand.Chance(injuryChance))
                LastStandInjuries.ApplyStandingDamage(pawn, activeDamage);
        }
    }

    private static int RoundCount(int count, float fraction) => (int)MathF.Round(count * fraction);
}
