using System.Collections.Generic;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;
using xyzf.GD5ME.ConstructionCrew;
using xyzf.GD5ME.CropThief;
using xyzf.GD5ME.PassingLegion;

namespace xyzf.GD5ME.Settings;

internal sealed class EventSettingsPage
{
    // 分组和组内顺序固定，只显示当前已加载的条目。
    private static readonly (string titleKey, string[] events)[] Groups =
    [
        ("GD5ME_SettingsGroupBase", [
            IncidentWorker_ConstructionCrew.IncidentDefName, "GD5ME_ScrapMechRaid", "GD5ME_MechBurrowRaid",
            "GD5ME_FailedMechClusterLanding", "GD5ME_BlackMechShelter", "GD5ME_LastStand", "GD5ME_SoulReturn"
        ]),
        ("GD5ME_SettingsGroupExpansion", [
            EventWealthThresholds.HostileRefits, IncidentWorker_PassingLegion.IncidentDefName,
            "GD5ME_MechTunnelRaid", "GD5ME_LostAssaultTyrant"
        ]),
        ("GD5ME_SettingsGroupFusion", [
            "GD5ME_SeedreaperCultivationRain", IncidentWorker_CropThief.DefName, "GD5ME_ChameleonRaid", "GD5ME_AllDisguisedRaid",
            "GD5ME_GiganticMechRaid"
        ])
    ];

    private readonly record struct CachedEntry(string Id, string Label, string Description, bool IsQuest);
    private readonly record struct CachedGroup(string Title, List<CachedEntry> Entries);

    private readonly EventSettingsListing ui = new();
    private readonly HostileRefitSettingsPanel refitPanel = new();
    private List<CachedGroup> cachedGroups;
    private string cachedResetLabel;
    private float cachedRefitWealth = float.NaN;
    private string cachedRefitDescription;
    private Vector2 scroll;
    private float height;

    internal void CommitPendingWeights() => refitPanel.CommitPending();

    internal void Close()
    {
        refitPanel.Clear();
        ui.Clear();
        cachedGroups = null;
        cachedResetLabel = null;
        cachedRefitWealth = float.NaN;
        cachedRefitDescription = null;
        scroll = Vector2.zero;
        height = 0f;
    }

    private void EnsureCache()
    {
        if (cachedGroups != null)
            return;

        cachedResetLabel = "GD5ME_SettingsResetAll".Translate();
        cachedGroups = new List<CachedGroup>(Groups.Length);
        for (int g = 0; g < Groups.Length; g++)
        {
            var (titleKey, events) = Groups[g];
            List<CachedEntry> entries = null;
            for (int e = 0; e < events.Length; e++)
            {
                string id = events[e];
                string label = EventSettingsTitles.For(id, out bool isQuest);
                if (label == null)
                    continue;

                entries ??= new List<CachedEntry>(events.Length);
                string description = id switch
                {
                    EventWealthThresholds.HostileRefits => null,
                    IncidentWorker_CropThief.DefName => DefDatabase<IncidentDef>.GetNamed(id).letterText,
                    _ => (id + "_SettingsDescription").Translate().ToString()
                };
                entries.Add(new CachedEntry(id, label, description, isQuest));
            }
            if (entries != null)
                cachedGroups.Add(new CachedGroup(titleKey.Translate(), entries));
        }
    }

    internal void Draw(Rect rect, MoreEventsSettings settings)
    {
        EnsureCache();
        string resetLabel = cachedResetLabel;
        Rect view = new(0f, 0f, Mathf.Max(1f, rect.width - 20f), Mathf.Max(rect.height, height));
        Widgets.BeginScrollView(rect, ref scroll, view);
        ui.Begin(view, scroll.y, rect.height);
        bool firstGroup = true;
        for (int g = 0; g < cachedGroups.Count; g++)
        {
            CachedGroup group = cachedGroups[g];
            if (ui.GroupTitle(group.Title, firstGroup ? resetLabel : null))
                ConfirmResetAll(settings);
            firstGroup = false;

            List<CachedEntry> entries = group.Entries;
            for (int e = 0; e < entries.Count; e++)
            {
                CachedEntry entry = entries[e];
                if (entry.Id == EventWealthThresholds.HostileRefits)
                    DrawRefits(settings, entry.Label);
                else
                    DrawEvent(settings, entry);
                ui.Gap();
            }
        }

        if (firstGroup && ui.Button(resetLabel))
            ConfirmResetAll(settings);
        height = Mathf.Max(rect.height, ui.Height + 8f);
        ui.End();
        Widgets.EndScrollView();
        scroll.y = Mathf.Clamp(scroll.y, 0f, height - rect.height);
    }

    private void ConfirmResetAll(MoreEventsSettings settings)
    {
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("GD5ME_SettingsConfirmResetAll".Translate(), () =>
        {
            refitPanel.Clear();
            settings.ResetToDefaults();
            ui.ClearNumberBuffers();
        }));
    }

    private void DrawEvent(MoreEventsSettings settings, CachedEntry entry)
    {
        string id = entry.Id;
        bool previous = MoreEventsMod.IsEventEnabled(id);
        bool enabled = previous;
        bool open = ui.Header(id, entry.Label, entry.Description, ref enabled);
        if (enabled != previous)
        {
            if (enabled)
                settings.disabledEvents.Remove(id);
            else
                settings.disabledEvents.Add(id);
        }
        if (!open)
            return;

        ui.BeginDetails();
        DrawTriggerSettings(id, settings, entry.IsQuest);
        settings.raidStrength.Draw(ui, id);
        switch (id)
        {
            case IncidentWorker_ConstructionCrew.IncidentDefName:
                settings.crewAftermath.Draw(ui, "GD5ME_CrewAftermathTip".Translate());
                break;
            case IncidentWorker_PassingLegion.IncidentDefName:
                settings.legionAftermath.Draw(ui, "GD5ME_LegionAftermathTip".Translate());
                break;
            case "GD5ME_LostAssaultTyrant":
                ui.Check("GD5ME_AllowRepeatLostAssaultTyrant".Translate(), ref settings.allowRepeatLostAssaultTyrant,
                    "GD5ME_AllowRepeatLostAssaultTyrantTip".Translate());
                ui.Check("GD5ME_UseCuteTyrantEmote".Translate(), ref settings.useCuteTyrantEmote,
                    "GD5ME_UseCuteTyrantEmoteTip".Translate());
                break;
            case "GD5ME_LastStand":
                ui.Check("GD5ME_RealtimeLastStand".Translate(), ref settings.realtimeLastStand,
                    "GD5ME_RealtimeLastStandTip".Translate());
                break;
            case "GD5ME_SeedreaperCultivationRain":
                settings.cultivationRain.Draw(ui);
                break;
            case "GD5ME_GiganticMechRaid":
                settings.giganticMechRaid.Draw(ui);
                break;
        }
        DrawResetButton(settings, id, entry.Label, entry.IsQuest);
        ui.EndDetails();
    }

    private void DrawTriggerSettings(string id, MoreEventsSettings settings, bool isQuest)
    {
        int previousDay = settings.EarliestDayFor(id);
        int day = previousDay;
        float previous = settings.wealthThresholds.Get(id);
        float value = previous;
        ui.TriggerNumbers(ref day, ref value);
        if (day != previousDay)
            settings.SetEarliestDay(id, day);
        if (value != previous)
            settings.wealthThresholds.Set(id, value);

        if (StorytellerIncidentSettings.HasCooldown(id))
        {
            float previousCooldown = settings.CooldownDaysFor(id);
            float cooldown = previousCooldown;
            ui.Number("GD5ME_SettingsCooldownDays".Translate(), ref cooldown, 0f, MoreEventsSettings.MaximumDays,
                "GD5ME_SettingsCooldownDaysTip".Translate());
            if (cooldown != previousCooldown)
                settings.SetCooldownDays(id, cooldown);
        }

        if (StorytellerIncidentSettings.HasWeight(id))
        {
            float previousWeight = settings.weights.Get(id);
            float weight = previousWeight;
            string tipKey = isQuest ? "GD5ME_SettingsQuestWeightTip" : "GD5ME_SettingsEventWeightTip";
            ui.Number("GD5ME_SettingsEventWeight".Translate(), ref weight, 0f, EventWeightSettings.Maximum,
                tipKey.Translate());
            if (weight != previousWeight)
                settings.weights.Set(id, weight);
        }
    }

    private void DrawResetButton(MoreEventsSettings settings, string id, string label, bool isQuest)
    {
        ui.Gap();
        string key = isQuest ? "GD5ME_ResetQuestSettings" : "GD5ME_ResetEventSettings";
        if (ui.Button(key.Translate()))
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("GD5ME_ConfirmResetEntry".Translate(label), () =>
            {
                if (id == EventWealthThresholds.HostileRefits)
                    refitPanel.Clear();
                settings.ResetEntryToDefaults(id);
                ui.ClearNumberBuffers(id);
            }));
    }

    private void DrawRefits(MoreEventsSettings settings, string label)
    {
        const string id = EventWealthThresholds.HostileRefits;
        bool enabled = settings.enableHostileMechRefits;
        float wealth = settings.wealthThresholds.Get(id);
        if (wealth != cachedRefitWealth || cachedRefitDescription == null)
        {
            cachedRefitWealth = wealth;
            // 整万的门槛可按语言显示为「200万」或「2,000,000」。
            string amount = wealth >= 10_000f && wealth % 10_000f == 0f
                ? "GD5ME_SettingsWealthInTenThousands".Translate((wealth / 10_000f).ToString("0"), wealth.ToString("N0")).ToString()
                : wealth.ToString();
            cachedRefitDescription = (id + "_SettingsDescription").Translate(amount);
        }

        bool open = ui.Header(id, label, cachedRefitDescription,
            ref enabled, GDSettings.ReinforceNotApply);
        if (enabled != settings.enableHostileMechRefits)
            MoreEventsMod.SetHostileMechRefits(enabled);
        if (!open)
        {
            refitPanel.CommitPending();
            return;
        }

        ui.BeginDetails();
        if (GDSettings.ReinforceNotApply)
            ui.Label("GD5ME_HostileMechRefitsDisabledByBase".Translate());
        DrawTriggerSettings(id, settings, isQuest: false);
        refitPanel.Draw(ui, settings.hostileRefits);
        DrawResetButton(settings, id, label, isQuest: false);
        ui.EndDetails();
    }
}
