using GD3;
using UnityEngine;
using Verse;
using xyzf.GD5ME.ConstructionCrew;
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
            "GD5ME_SeedreaperCultivationRain", "GD5ME_ChameleonRaid", "GD5ME_AllDisguisedRaid"
        ])
    ];

    private readonly EventSettingsListing ui = new();
    private readonly HostileRefitSettingsPanel refitPanel = new();
    private Vector2 scroll;
    private float height;

    internal void CommitPendingWeights() => refitPanel.CommitPending(save: false);

    internal void Close()
    {
        refitPanel.Clear();
        ui.Clear();
        scroll = Vector2.zero;
        height = 0f;
    }

    internal void Draw(Rect rect, MoreEventsSettings settings)
    {
        string resetLabel = "GD5ME_SettingsResetAll".Translate();
        Rect view = new(0f, 0f, Mathf.Max(1f, rect.width - 20f), Mathf.Max(rect.height, height));
        Widgets.BeginScrollView(rect, ref scroll, view);
        ui.Begin(view);
        bool firstGroup = true;
        foreach (var (titleKey, events) in Groups)
        {
            bool showTitle = true;
            foreach (string id in events)
            {
                string label = EventSettingsTitles.For(id, out bool isQuest);
                if (label == null)
                    continue;
                if (showTitle)
                {
                    if (ui.GroupTitle(titleKey.Translate(), firstGroup ? resetLabel : null))
                        ConfirmResetAll(settings);
                    showTitle = false;
                    firstGroup = false;
                }
                if (id == EventWealthThresholds.HostileRefits)
                    DrawRefits(settings, label);
                else
                    DrawEvent(settings, id, label, isQuest);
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

    private void DrawEvent(MoreEventsSettings settings, string id, string label, bool isQuest)
    {
        bool previous = MoreEventsMod.IsEventEnabled(id);
        bool enabled = previous;
        bool open = ui.Header(id, label, (id + "_SettingsDescription").Translate(), ref enabled);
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
        DrawTriggerSettings(id, settings, isQuest);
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
        }
        DrawResetButton(settings, id, label, isQuest);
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
        // 整万的门槛可按语言显示为「200万」或「2,000,000」。
        string amount = wealth >= 10_000f && wealth % 10_000f == 0f
            ? "GD5ME_SettingsWealthInTenThousands".Translate((wealth / 10_000f).ToString("0"), wealth.ToString("N0")).ToString()
            : wealth.ToString();
        bool open = ui.Header(id, label, (id + "_SettingsDescription").Translate(amount),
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
