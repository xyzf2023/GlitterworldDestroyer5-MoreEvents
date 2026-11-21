using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeapons
{
    internal static ThingDef ChooseFor(PawnKindDef kind, out ThingDef stuff)
    {
        stuff = null;
        if (kind?.race?.race?.ToolUser != true || kind.weaponTags.NullOrEmpty())
            return null;

        // 沿用原版已加载的武器和材料组合，只挑选供伪装显示的 Def。
        float budget = kind.weaponMoney.RandomInRange;
        int seed = Rand.Int;
        var choices = PawnWeaponGenerator.AllWeaponPairs.Where(pair => pair.Price <= budget
            && kind.weaponTags.Any(pair.thing.weaponTags.Contains)
            && (kind.weaponStuffOverride == null || pair.stuff == kind.weaponStuffOverride)
            && (pair.stuff == null || pair.stuff.stuffProps.allowedInStuffGeneration)
            && (pair.thing.generateAllowChance >= 1f || Rand.ChanceSeeded(pair.thing.generateAllowChance, seed ^ pair.thing.shortHash)));

        if (!choices.TryRandomElementByWeight(pair => pair.Commonality * pair.Price, out ThingStuffPair selected))
            return null;

        stuff = selected.stuff;
        return selected.thing;
    }
}
