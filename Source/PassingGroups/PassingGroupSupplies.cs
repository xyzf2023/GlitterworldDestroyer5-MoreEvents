using System;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.PassingGroups;

internal static class PassingGroupSupplies
{
    internal static int CountThatFits(ThingDef def, double availableMass)
    {
        float unitMass = def.GetStatValueAbstract(StatDefOf.Mass);
        if (!(unitMass > 0f))
            return 0;

        double count = Math.Floor(availableMass / unitMass);
        return count is >= 1 and <= int.MaxValue ? (int)count : 0;
    }

    internal static bool TryAddStacks(ThingOwner inventory, ThingDef def, int count)
    {
        if (def.stackLimit < 1)
            return false;

        while (count > 0)
        {
            Thing stack = ThingMaker.MakeThing(def);
            stack.stackCount = Math.Min(def.stackLimit, count);
            count -= stack.stackCount;
            if (!inventory.TryAdd(stack))
            {
                stack.Destroy();
                return false;
            }
        }
        return true;
    }
}
