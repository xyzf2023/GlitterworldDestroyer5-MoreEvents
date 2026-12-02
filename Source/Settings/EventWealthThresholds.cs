using System;
using System.Collections.Generic;
using Verse;
using xyzf.GD5ME.ConstructionCrew;

namespace xyzf.GD5ME.Settings;

internal sealed class EventWealthThresholds : IExposable
{
    internal const float Maximum = 1_000_000_000f;
    internal const string HostileRefits = "HostileMechRefits";

    // 没有单独财富要求的事件默认从零开始，配置文件只需保存玩家改过的值。
    internal static float DefaultFor(string id) => id switch
    {
        "GD5ME_MechBurrowRaid" => 300_000f,
        IncidentWorker_ConstructionCrew.IncidentDefName or "GD5ME_BlackMechShelter" => 500_000f,
        "GD5ME_PassingLegion" or "GD5ME_MechTunnelRaid" or "GD5ME_LostAssaultTyrant"
            or "GD5ME_ChameleonRaid" or "GD5ME_AllDisguisedRaid" or "GD5ME_GiganticMechRaid" => 1_000_000f,
        "GD5ME_LastStand" => 1_500_000f,
        HostileRefits => 2_000_000f,
        _ => 0f
    };

    private Dictionary<string, float> overrides = new();

    internal float Get(string id) => overrides.TryGetValue(id, out float value) ? value : DefaultFor(id);

    internal void Set(string id, float value)
    {
        float original = DefaultFor(id);
        value = float.IsFinite(value) ? Math.Clamp(value, 0f, Maximum) : original;
        if (value == original)
            overrides.Remove(id);
        else
            overrides[id] = value;
    }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref overrides, "overrides", LookMode.Value, LookMode.Value);
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;
        overrides ??= new();
        foreach (string id in new List<string>(overrides.Keys))
            Set(id, overrides[id]);
    }
}
