using System;
using System.Collections.Generic;
using Verse;
using xyzf.GD5ME.ConstructionCrew;

namespace xyzf.GD5ME.Settings;

internal sealed class EventWeightSettings
{
    internal const float Maximum = 1_000_000_000f;
    private const string Crew = IncidentWorker_ConstructionCrew.IncidentDefName;
    private const float LegacyMaximumCrewMultiplier = 100f;
    private Dictionary<string, float> overrides = new();
    private float legacyCrewMultiplier = 1f;

    internal float Get(string id)
    {
        if (overrides.TryGetValue(id, out float weight))
            return weight;

        float defaultWeight = StorytellerIncidentSettings.DefaultWeight(id);
        // 设置比 Def 更早载入；首次读取时才有原始权重可供换算。
        if (id == Crew && legacyCrewMultiplier != 1f)
        {
            weight = Math.Clamp(defaultWeight * legacyCrewMultiplier, 0f, Maximum);
            legacyCrewMultiplier = 1f;
            overrides[id] = weight;
            return weight;
        }
        return defaultWeight;
    }

    internal void Set(string id, float weight)
    {
        float defaultWeight = StorytellerIncidentSettings.DefaultWeight(id);
        weight = float.IsFinite(weight) ? Math.Clamp(weight, 0f, Maximum) : defaultWeight;
        if (id == Crew)
            legacyCrewMultiplier = 1f;
        if (weight == defaultWeight)
            overrides.Remove(id);
        else
            overrides[id] = weight;
        StorytellerIncidentSettings.ApplyWeight(id, weight);
    }

    internal void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.Saving && legacyCrewMultiplier != 1f)
            Get(Crew);
        Scribe_Collections.Look(ref overrides, "eventWeights", LookMode.Value, LookMode.Value);
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;

        if (overrides == null)
        {
            overrides = new();
            if (Scribe.EnterNode("constructionCrew"))
            {
                try
                {
                    Scribe_Values.Look(ref legacyCrewMultiplier, "weightMultiplier", 1f);
                    legacyCrewMultiplier = float.IsFinite(legacyCrewMultiplier)
                        ? Math.Clamp(legacyCrewMultiplier, 0f, LegacyMaximumCrewMultiplier) : 1f;
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            return;
        }

        foreach (string id in new List<string>(overrides.Keys))
        {
            float weight = overrides[id];
            if (float.IsFinite(weight))
                overrides[id] = Math.Clamp(weight, 0f, Maximum);
            else
                overrides.Remove(id);
        }
    }
}
