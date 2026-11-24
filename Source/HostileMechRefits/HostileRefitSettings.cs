using System;
using System.Collections.Generic;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

internal enum RefitMode
{
    Guaranteed,
    Optional,
    Disabled
}

public sealed class HostileRefitSettings : IExposable
{
    private const int DefaultWeight = 1;
    private static readonly IntRange DefaultCountRange = new(1, 3);

    private IntRange countRange = DefaultCountRange;
    private Dictionary<int, int> countWeights = new();
    private Dictionary<string, int> positiveItemWeights = new();
    private Dictionary<string, RefitMode> itemModes = new();

    internal bool customCountWeights;
    internal bool editItemWeights;

    private static RefitMode DefaultMode(string id) => id switch
    {
        "QCWF_SkipFightBackDevice" or "QCWF_AutoBlink" => RefitMode.Disabled,
        _ => RefitMode.Guaranteed
    };

    internal RefitMode GetMode(string id) => itemModes.GetValueOrDefault(id, DefaultMode(id));

    // 单次查询模式与生效权重，避免对同一改件重复查找 itemModes 字典。
    internal (RefitMode mode, int weight) GetEffectiveSetting(string id, bool special)
    {
        RefitMode rawMode = GetMode(id);
        if (special)
        {
            if (rawMode == RefitMode.Optional)
                return (RefitMode.Optional, positiveItemWeights.GetValueOrDefault(id, DefaultWeight));
            return (rawMode, 0);
        }

        if (rawMode == RefitMode.Disabled)
            return (RefitMode.Disabled, 0);
        return (RefitMode.Optional, positiveItemWeights.GetValueOrDefault(id, DefaultWeight));
    }

    internal void SetMode(string id, RefitMode mode)
    {
        if (mode == DefaultMode(id))
            itemModes.Remove(id);
        else
            itemModes[id] = mode;
    }

    internal int GetItemWeight(string id) => GetMode(id) == RefitMode.Disabled
        ? 0 : positiveItemWeights.GetValueOrDefault(id, DefaultWeight);

    internal void SetItemWeight(string id, int weight, bool special)
    {
        if (special && GetMode(id) == RefitMode.Guaranteed)
            return;

        if (weight == DefaultWeight)
            positiveItemWeights.Remove(id);
        else if (weight > 0)
            positiveItemWeights[id] = weight;

        SetItemEnabled(id, weight > 0, special);
    }

    internal void SetItemEnabled(string id, bool enabled, bool special)
    {
        if (special && GetMode(id) == RefitMode.Guaranteed)
            return;

        // 普通改件启用时清除模式覆盖，由候选池按权重抽取。
        RefitMode enabledMode = special ? RefitMode.Optional : RefitMode.Guaranteed;
        SetMode(id, enabled ? enabledMode : RefitMode.Disabled);
    }

    internal IntRange CountRangeFor(int globalMaximum)
    {
        globalMaximum = Math.Max(0, globalMaximum);
        // 候选减少时仅收窄生效范围，保留玩家设置的上下限。
        return new IntRange(Math.Min(countRange.min, globalMaximum), Math.Min(countRange.max, globalMaximum));
    }

    internal void SetCountRange(IntRange range) =>
        countRange = new IntRange(Math.Max(0, range.TrueMin), Math.Max(0, range.TrueMax));

    internal int GetCountWeight(int count) => countWeights.GetValueOrDefault(count, DefaultWeight);

    internal void SetCountWeight(int count, int weight)
    {
        if (count < 0)
            return;

        weight = Math.Max(0, weight);
        if (weight == DefaultWeight)
            countWeights.Remove(count);
        else
            countWeights[count] = weight;
    }

    internal void SetCustomCountWeights(bool enabled)
    {
        customCountWeights = enabled;
        countWeights.Clear();
    }

    internal long TotalCountWeight(IntRange range)
    {
        long total = ((long)range.max - range.min + 1) * DefaultWeight;
        foreach (var (count, weight) in countWeights)
        {
            if (count >= range.min && count <= range.max)
                total += (long)weight - DefaultWeight;
        }
        return total;
    }

    internal double CountProbability(int count, IntRange range, long totalWeight)
    {
        if (count < range.min || count > range.max)
            return 0d;

        return customCountWeights && totalWeight > 0
            ? (double)GetCountWeight(count) / totalWeight
            : 1d / ((long)range.max - range.min + 1);
    }

    internal int RollCount(int globalMaximum)
    {
        IntRange range = CountRangeFor(globalMaximum);
        if (range.min == range.max)
            return range.min;

        long totalWeight = customCountWeights ? TotalCountWeight(range) : 0;
        if (totalWeight <= 0)
            return Rand.RangeInclusive(range.min, range.max);

        double roll = Rand.Value * totalWeight;
        double acc = 0d;
        for (int count = range.min; count < range.max; count++)
        {
            acc += GetCountWeight(count);
            if (roll < acc)
                return count;
        }
        return range.max;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref countRange, nameof(countRange), DefaultCountRange);
        Scribe_Values.Look(ref customCountWeights, nameof(customCountWeights));
        Scribe_Values.Look(ref editItemWeights, nameof(editItemWeights));
        Scribe_Collections.Look(ref countWeights, nameof(countWeights), LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref positiveItemWeights, nameof(positiveItemWeights), LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref itemModes, nameof(itemModes), LookMode.Value, LookMode.Value);
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;

        SetCountRange(countRange);
        countWeights ??= new();
        positiveItemWeights ??= new();
        itemModes ??= new();

        // 设置早于 Def 加载，按配置值校验，保留未加载改件的选择。
        foreach (int count in new List<int>(countWeights.Keys))
        {
            if (count < 0)
                countWeights.Remove(count);
            else if (countWeights[count] < 0)
                countWeights[count] = 0;
        }
        foreach (string id in new List<string>(positiveItemWeights.Keys))
        {
            if (positiveItemWeights[id] <= DefaultWeight)
                positiveItemWeights.Remove(id);
        }
        foreach (string id in new List<string>(itemModes.Keys))
        {
            if (itemModes[id] is not (RefitMode.Guaranteed or RefitMode.Disabled or RefitMode.Optional)
                || itemModes[id] == DefaultMode(id))
                itemModes.Remove(id);
        }
    }
}
