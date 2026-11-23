using System;
using RimWorld;
using UnityEngine;
using Verse;
using xyzf.GD5ME.Settings;

namespace xyzf.GD5ME.CultivationRain;

public sealed class CultivationRainSettings : IExposable
{
    private const int MinimumDays = 1;
    private const int MaximumDays = 15;
    private const int MinimumRangeWidth = 1;
    private const int DefaultFixedDays = 3;
    private static readonly IntRange DefaultRandomDays = new(2, 4);

    private bool randomDuration;
    private int fixedDays = DefaultFixedDays;
    private IntRange randomDays = DefaultRandomDays;

    internal int RollDurationTicks()
    {
        if (!randomDuration)
            return fixedDays * GenDate.TicksPerDay;

        float days = Rand.Range((float)randomDays.min, randomDays.max);
        return Mathf.RoundToInt(days * GenDate.TicksPerDay);
    }

    internal void Draw(EventSettingsListing ui)
    {
        ui.Check("GD5ME_CultivationRainRandom".Translate(), ref randomDuration,
            "GD5ME_CultivationRainRandomTip".Translate());
        string label = "GD5ME_CultivationRainDuration".Translate();
        if (randomDuration)
            ui.RangeSlider(label, ref randomDays, MinimumDays, MaximumDays, MinimumRangeWidth, "PeriodDays");
        else
            ui.Slider(label, ref fixedDays, MinimumDays, MaximumDays,
                (fixedDays * GenDate.TicksPerDay).ToStringTicksToDays("F0"));
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref randomDuration, nameof(randomDuration), false);
        Scribe_Values.Look(ref fixedDays, nameof(fixedDays), DefaultFixedDays);
        Scribe_Values.Look(ref randomDays, nameof(randomDays), DefaultRandomDays);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            fixedDays = Math.Clamp(fixedDays, MinimumDays, MaximumDays);
            randomDays.min = Math.Clamp(randomDays.min, MinimumDays, MaximumDays - MinimumRangeWidth);
            randomDays.max = Math.Clamp(randomDays.max, randomDays.min + MinimumRangeWidth, MaximumDays);
        }
    }
}
