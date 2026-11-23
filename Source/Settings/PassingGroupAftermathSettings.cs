using System;
using Verse;

namespace xyzf.GD5ME.Settings;

internal sealed class PassingGroupAftermathSettings : IExposable
{
    private const float MaximumStrength = 100f;
    private readonly float defaultStrength;
    internal bool enabled;
    internal float strengthMultiplier;

    public PassingGroupAftermathSettings(float defaultStrength)
    {
        this.defaultStrength = defaultStrength;
        ResetToDefaults();
    }

    internal void ResetToDefaults()
    {
        enabled = true;
        strengthMultiplier = defaultStrength;
    }

    internal void Draw(EventSettingsListing ui, string enabledTip)
    {
        ui.Section("GD5ME_PassingGroupAftermath".Translate(), "GD5ME_PassingGroupAftermathTip".Translate());
        ui.Check("GD5ME_AllowAftermathCluster".Translate(), ref enabled, enabledTip);
        ui.Number("GD5ME_AftermathClusterStrength".Translate(), ref strengthMultiplier, 0f, MaximumStrength,
            "GD5ME_AftermathClusterStrengthTip".Translate());
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref enabled, "allowAftermathCluster", true);
        // 沿用原建设队配置键，已调整的倍率可直接读取。
        Scribe_Values.Look(ref strengthMultiplier, "aftermathThreatMultiplier", defaultStrength);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            strengthMultiplier = float.IsFinite(strengthMultiplier)
                ? Math.Clamp(strengthMultiplier, 0f, MaximumStrength) : defaultStrength;
    }
}
