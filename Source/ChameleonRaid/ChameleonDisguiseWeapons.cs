using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeapons
{
    private static readonly Dictionary<PawnKindDef, ThingStuffPair[]> CandidateCache = new();
    private static readonly List<ThingStuffPair> TempChoices = new();

    internal static ThingDef ChooseFor(PawnKindDef kind, out ThingDef stuff)
    {
        stuff = null;
        if (kind?.race?.race?.ToolUser != true || kind.weaponTags.NullOrEmpty())
            return null;

        ThingStuffPair[] candidates = GetCandidates(kind);
        if (candidates.Length == 0)
            return null;

        // 沿用原版已加载的武器和材料组合，只挑选供伪装显示的 Def。
        float budget = kind.weaponMoney.RandomInRange;
        int seed = Rand.Int;
        TempChoices.Clear();
        float totalWeight = 0f;
        for (int i = 0; i < candidates.Length; i++)
        {
            ThingStuffPair pair = candidates[i];
            if (pair.Price > budget)
                continue;
            if (pair.thing.generateAllowChance < 1f
                && !Rand.ChanceSeeded(pair.thing.generateAllowChance, seed ^ pair.thing.shortHash))
            {
                continue;
            }

            float weight = pair.Commonality * pair.Price;
            if (weight <= 0f)
                continue;

            TempChoices.Add(pair);
            totalWeight += weight;
        }

        if (TempChoices.Count == 0 || totalWeight <= 0f)
        {
            TempChoices.Clear();
            return null;
        }

        float pick = Rand.Value * totalWeight;
        ThingStuffPair selected = TempChoices[TempChoices.Count - 1];
        float acc = 0f;
        for (int i = 0; i < TempChoices.Count; i++)
        {
            acc += TempChoices[i].Commonality * TempChoices[i].Price;
            if (pick <= acc)
            {
                selected = TempChoices[i];
                break;
            }
        }
        TempChoices.Clear();

        stuff = selected.stuff;
        return selected.thing;
    }

    private static ThingStuffPair[] GetCandidates(PawnKindDef kind)
    {
        if (CandidateCache.TryGetValue(kind, out ThingStuffPair[] cached))
            return cached;

        List<ThingStuffPair> allPairs = PawnWeaponGenerator.AllWeaponPairs;
        List<string> kindTags = kind.weaponTags;
        ThingDef stuffOverride = kind.weaponStuffOverride;
        List<ThingStuffPair> matched = new();

        for (int i = 0; i < allPairs.Count; i++)
        {
            ThingStuffPair pair = allPairs[i];
            if (stuffOverride != null && pair.stuff != stuffOverride)
                continue;
            if (pair.stuff != null && !pair.stuff.stuffProps.allowedInStuffGeneration)
                continue;
            if (HasAnyMatchingTag(pair.thing.weaponTags, kindTags))
                matched.Add(pair);
        }

        cached = matched.ToArray();
        CandidateCache[kind] = cached;
        return cached;
    }

    private static bool HasAnyMatchingTag(List<string> thingTags, List<string> kindTags)
    {
        if (thingTags.NullOrEmpty())
            return false;

        for (int i = 0; i < kindTags.Count; i++)
        {
            string tag = kindTags[i];
            for (int j = 0; j < thingTags.Count; j++)
            {
                if (thingTags[j] == tag)
                    return true;
            }
        }
        return false;
    }
}
