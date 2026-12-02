using System;
using System.Collections.Generic;
using Verse;
using xyzf.GD5ME.BlackMechShelter;

namespace xyzf.GD5ME.Settings;

public sealed class RaidStrengthSettings : IExposable
{
    internal const float MinimumMultiplier = 0.01f;
    internal const float MaximumMultiplier = 100f;

    private const float DefaultVanillaMultiplier = 1f;
    private const float DefaultBurrowMultiplier = 0.8f;
    private const float DefaultShelterWave1 = 1.5f;
    private const float DefaultShelterWave2 = 1.5f;
    private const float DefaultShelterWave3 = 2f;
    private const float DefaultShelterWave4 = 2.5f;

    internal float scrapMechRaid = DefaultVanillaMultiplier;
    internal float mechBurrowRaid = DefaultBurrowMultiplier;
    internal float mechPitRaid = DefaultBurrowMultiplier;
    internal float chameleonRaid = DefaultVanillaMultiplier;
    internal float allDisguisedRaid = DefaultVanillaMultiplier;
    internal float giganticMechRaid = DefaultVanillaMultiplier;
    private float shelterWave1 = DefaultShelterWave1;
    private float shelterWave2 = DefaultShelterWave2;
    private float shelterWave3 = DefaultShelterWave3;
    private float shelterWave4 = DefaultShelterWave4;

    internal List<float> CaptureShelterWaveMultipliers() => [shelterWave1, shelterWave2, shelterWave3, shelterWave4];

    // 旧存档未保存每波倍率时，继续使用任务原有的各波倍率。
    internal static float DefaultShelterWaveMultiplier(int waveIndex) => waveIndex switch
    {
        0 => DefaultShelterWave1,
        1 => DefaultShelterWave2,
        2 => DefaultShelterWave3,
        3 => DefaultShelterWave4,
        _ => throw new ArgumentOutOfRangeException(nameof(waveIndex))
    };

    internal void Normalize()
    {
        scrapMechRaid = NormalizeMultiplier(scrapMechRaid, DefaultVanillaMultiplier);
        mechBurrowRaid = NormalizeMultiplier(mechBurrowRaid, DefaultBurrowMultiplier);
        mechPitRaid = NormalizeMultiplier(mechPitRaid, DefaultBurrowMultiplier);
        chameleonRaid = NormalizeMultiplier(chameleonRaid, DefaultVanillaMultiplier);
        allDisguisedRaid = NormalizeMultiplier(allDisguisedRaid, DefaultVanillaMultiplier);
        giganticMechRaid = NormalizeMultiplier(giganticMechRaid, DefaultVanillaMultiplier);
        shelterWave1 = NormalizeMultiplier(shelterWave1, DefaultShelterWave1);
        shelterWave2 = NormalizeMultiplier(shelterWave2, DefaultShelterWave2);
        shelterWave3 = NormalizeMultiplier(shelterWave3, DefaultShelterWave3);
        shelterWave4 = NormalizeMultiplier(shelterWave4, DefaultShelterWave4);
    }

    private static float NormalizeMultiplier(float multiplier, float fallback) =>
        float.IsFinite(multiplier) ? Math.Clamp(multiplier, MinimumMultiplier, MaximumMultiplier) : fallback;

    internal void ResetFor(string eventId)
    {
        switch (eventId)
        {
            case "GD5ME_ScrapMechRaid":
                scrapMechRaid = DefaultVanillaMultiplier;
                break;
            case "GD5ME_MechBurrowRaid":
                mechBurrowRaid = DefaultBurrowMultiplier;
                break;
            case "GD5ME_MechTunnelRaid":
                mechPitRaid = DefaultBurrowMultiplier;
                break;
            case "GD5ME_ChameleonRaid":
                chameleonRaid = DefaultVanillaMultiplier;
                break;
            case "GD5ME_AllDisguisedRaid":
                allDisguisedRaid = DefaultVanillaMultiplier;
                break;
            case "GD5ME_GiganticMechRaid":
                giganticMechRaid = DefaultVanillaMultiplier;
                break;
            case "GD5ME_BlackMechShelter":
                shelterWave1 = DefaultShelterWave1;
                shelterWave2 = DefaultShelterWave2;
                shelterWave3 = DefaultShelterWave3;
                shelterWave4 = DefaultShelterWave4;
                break;
        }
    }

    internal void Draw(EventSettingsListing ui, string eventId)
    {
        switch (eventId)
        {
            case "GD5ME_ScrapMechRaid":
                DrawMultiplier(ui, ref scrapMechRaid);
                break;
            case "GD5ME_MechBurrowRaid":
                DrawMultiplier(ui, ref mechBurrowRaid);
                break;
            case "GD5ME_MechTunnelRaid":
                DrawMultiplier(ui, ref mechPitRaid);
                break;
            case "GD5ME_ChameleonRaid":
                DrawMultiplier(ui, ref chameleonRaid);
                break;
            case "GD5ME_AllDisguisedRaid":
                DrawMultiplier(ui, ref allDisguisedRaid);
                break;
            case "GD5ME_GiganticMechRaid":
                DrawMultiplier(ui, ref giganticMechRaid);
                break;
            case "GD5ME_BlackMechShelter":
                DrawMultiplier(ui, ref shelterWave1, 1);
                DrawMultiplier(ui, ref shelterWave2, 2);
                DrawMultiplier(ui, ref shelterWave3, 3);
                DrawMultiplier(ui, ref shelterWave4, 4);
                break;
        }
    }

    private static void DrawMultiplier(EventSettingsListing ui, ref float multiplier, int wave = 0)
    {
        string label = wave == 0 ? "GD5ME_RaidStrengthMultiplier".Translate()
            : "GD5ME_ShelterRaidWaveMultiplier".Translate(wave);
        string description = wave == 0 ? "GD5ME_RaidStrengthMultiplierTip".Translate()
            : "GD5ME_ShelterRaidWaveMultiplierTip".Translate(wave);
        if (wave > 1)
            description += "\n" + "GD5ME_ShelterRaidWaveWealthTip".Translate(
                (wave * QuestNode_Root_BlackMechShelter.WealthPerTier).ToString("N0"));
        float previous = MathF.Round(multiplier * 100f, 2);
        float percent = previous;
        ui.Number(label, ref percent, MinimumMultiplier * 100f, MaximumMultiplier * 100f, description);
        if (percent != previous)
            multiplier = MathF.Round(percent, 2) / 100f;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref scrapMechRaid, nameof(scrapMechRaid), DefaultVanillaMultiplier);
        Scribe_Values.Look(ref mechBurrowRaid, nameof(mechBurrowRaid), DefaultBurrowMultiplier);
        Scribe_Values.Look(ref mechPitRaid, nameof(mechPitRaid), DefaultBurrowMultiplier);
        Scribe_Values.Look(ref chameleonRaid, nameof(chameleonRaid), DefaultVanillaMultiplier);
        Scribe_Values.Look(ref allDisguisedRaid, nameof(allDisguisedRaid), DefaultVanillaMultiplier);
        Scribe_Values.Look(ref giganticMechRaid, nameof(giganticMechRaid), DefaultVanillaMultiplier);
        Scribe_Values.Look(ref shelterWave1, nameof(shelterWave1), DefaultShelterWave1);
        Scribe_Values.Look(ref shelterWave2, nameof(shelterWave2), DefaultShelterWave2);
        Scribe_Values.Look(ref shelterWave3, nameof(shelterWave3), DefaultShelterWave3);
        Scribe_Values.Look(ref shelterWave4, nameof(shelterWave4), DefaultShelterWave4);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            Normalize();
    }
}
