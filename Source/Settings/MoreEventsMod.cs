using System.Collections.Generic;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;
using xyzf.GD5ME.ConstructionCrew;
using xyzf.GD5ME.CultivationRain;
using xyzf.GD5ME.GiganticMechRaid;
using xyzf.GD5ME.HostileMechRefits;
using xyzf.GD5ME.LastStand;
using xyzf.GD5ME.LostAssaultTyrant;
using xyzf.GD5ME.PassingLegion;
using xyzf.GD5ME.Settings;

namespace xyzf.GD5ME;

public sealed class MoreEventsMod : Mod
{
    private static MoreEventsSettings settings;
    private static ModContentPack modContentPack;
    private readonly EventSettingsPage page = new();

    internal static PassingGroupAftermathSettings CrewAftermath => settings.crewAftermath;
    internal static PassingGroupAftermathSettings LegionAftermath => settings.legionAftermath;
    internal static CultivationRainSettings CultivationRain => settings.cultivationRain;
    internal static GiganticMechRaidSettings GiganticMechRaid => settings.giganticMechRaid;
    internal static HostileRefitSettings HostileRefits => settings.hostileRefits;
    internal static float GetEventWeight(string id) => settings.weights.Get(id);
    internal static RaidStrengthSettings RaidStrength => settings.raidStrength;
    internal static float GetWealthThreshold(string eventId) => settings.wealthThresholds.Get(eventId);
    internal static float GetCooldownDays(string eventId) => settings.CooldownDaysFor(eventId);
    internal static bool IsQuestCoolingDown(string defName, int lastOfferTick) => lastOfferTick >= 0 &&
        Find.TickManager.TicksGame - lastOfferTick < GetCooldownDays(defName) * GenDate.TicksPerDay;
    internal static bool MeetsEarliestDay(string eventId) => GenDate.DaysPassed >= settings.EarliestDayFor(eventId);
    internal static bool OwnsIncident(IncidentDef incident) =>
        incident != null && ReferenceEquals(incident.modContentPack, modContentPack);

    internal static bool MeetsWealthThreshold(string eventId, Map colony)
    {
        float minimum = GetWealthThreshold(eventId);
        return minimum <= 0f || (colony is { Disposed: false } && colony.wealthWatcher.WealthTotal >= minimum);
    }

    internal static bool IsEventEnabled(string defName) => settings?.disabledEvents.Contains(defName) != true;

    internal static bool HostileMechRefitsAvailable { get; } = ModsConfig.IsActive(HostileMechRefitPool.ExpansionPackageId);
    internal static bool EnableHostileMechRefits => HostileMechRefitsAvailable && settings?.enableHostileMechRefits == true;
    public static bool UseCuteTyrantEmote => settings != null && settings.useCuteTyrantEmote;
    internal static bool AllowRepeatLostAssaultTyrant => settings?.allowRepeatLostAssaultTyrant == true;
    internal static bool UseRealtimeLastStand => settings?.realtimeLastStand == true;
    // 原公开接口表示暴君战铠是否固定安装，可选模式交给配件池抽取。
    public static bool EnableHostileTyrantArmor => settings == null
        || HostileRefits.GetMode(HostileMechRefitPool.TyrantArmorId) == RefitMode.Guaranteed;

    public MoreEventsMod(ModContentPack content) : base(content)
    {
        modContentPack = content;
        settings = GetSettings<MoreEventsSettings>();
    }

    public override string SettingsCategory()
    {
        return "GD5ME_SettingsCategory".Translate();
    }

    public override void DoSettingsWindowContents(Rect inRect)
    {
        page.Draw(inRect, settings);
    }

    public override void WriteSettings()
    {
        page.CommitPendingWeights();
        StorytellerIncidentSettings.Apply();
        base.WriteSettings();
        // 原版关闭设置窗时写盘，下次打开从列表顶部的折叠状态开始。
        page.Close();
    }

    internal static void SyncHostileMechRefitsWithBase()
    {
        // 启动和本体设置界面调用这里，袭击期间的临时开关不参与同步。
        if (!EnableHostileMechRefits || !GDSettings.ReinforceNotApply)
            return;

        settings.enableHostileMechRefits = false;
        HostileMechRefitWorld.ResetCurrentUnlock();
        settings.Write();
    }

    internal static void SetHostileMechRefits(bool enabled)
    {
        settings.enableHostileMechRefits = enabled;
        if (!enabled)
            HostileMechRefitWorld.ResetCurrentUnlock();
    }
}

public sealed class MoreEventsSettings : ModSettings
{
    internal const int MaximumDays = int.MaxValue / GenDate.TicksPerDay;
    private const float DefaultCrewClusterStrength = 1f;
    private const float DefaultLegionClusterStrength = 3f;
    private Dictionary<string, int> earliestDays = new();
    private Dictionary<string, float> cooldownDays = new();
    internal HashSet<string> disabledEvents = new();
    internal PassingGroupAftermathSettings crewAftermath = new(DefaultCrewClusterStrength);
    internal PassingGroupAftermathSettings legionAftermath = new(DefaultLegionClusterStrength);
    internal CultivationRainSettings cultivationRain = new();
    internal GiganticMechRaidSettings giganticMechRaid = new();
    internal EventWeightSettings weights = new();
    internal EventWealthThresholds wealthThresholds = new();
    internal RaidStrengthSettings raidStrength = new();
    internal HostileRefitSettings hostileRefits = new();
    public bool useCuteTyrantEmote;
    internal bool allowRepeatLostAssaultTyrant;
    public bool realtimeLastStand = true;
    public bool enableHostileMechRefits = true;

    // 原版 earliestDay 自上次定居起计算；本设置一律自本局开局起计算。
    private static int DefaultEarliestDay(string id) => id switch
    {
        "GD5ME_MechBurrowRaid" => 15,
        "GD5ME_MechTunnelRaid" => 60,
        _ => 0
    };

    internal int EarliestDayFor(string id) => earliestDays.TryGetValue(id, out int days) ? days : DefaultEarliestDay(id);

    internal void SetEarliestDay(string id, int days)
    {
        days = System.Math.Clamp(days, 0, MaximumDays);
        if (days == DefaultEarliestDay(id))
            earliestDays.Remove(id);
        else
            earliestDays[id] = days;
    }

    internal void ResetEntryToDefaults(string id)
    {
        disabledEvents.Remove(id);
        earliestDays.Remove(id);
        wealthThresholds.Set(id, EventWealthThresholds.DefaultFor(id));
        if (StorytellerIncidentSettings.HasCooldown(id))
            SetCooldownDays(id, StorytellerIncidentSettings.DefaultCooldown(id));
        if (StorytellerIncidentSettings.HasWeight(id))
            weights.Set(id, StorytellerIncidentSettings.DefaultWeight(id));

        raidStrength.ResetFor(id);
        switch (id)
        {
            case IncidentWorker_ConstructionCrew.IncidentDefName:
                crewAftermath.ResetToDefaults();
                break;
            case IncidentWorker_PassingLegion.IncidentDefName:
                legionAftermath.ResetToDefaults();
                break;
            case "GD5ME_SeedreaperCultivationRain":
                cultivationRain = new();
                break;
            case "GD5ME_GiganticMechRaid":
                giganticMechRaid = new();
                break;
            case IncidentWorker_LostAssaultTyrant.IncidentDefName:
                useCuteTyrantEmote = false;
                allowRepeatLostAssaultTyrant = false;
                break;
            case QuestNode_Root_LastStand.DefName:
                realtimeLastStand = true;
                break;
            case EventWealthThresholds.HostileRefits:
                ResetHostileMechRefitsSettings();
                break;
        }
    }

    internal float CooldownDaysFor(string id) => cooldownDays.TryGetValue(id, out float days)
        ? days : StorytellerIncidentSettings.DefaultCooldown(id);

    internal void SetCooldownDays(string id, float days)
    {
        if (!float.IsFinite(days))
            return;
        days = System.Math.Clamp(days, 0f, MaximumDays);
        if (days == StorytellerIncidentSettings.DefaultCooldown(id))
            cooldownDays.Remove(id);
        else
            cooldownDays[id] = days;
        StorytellerIncidentSettings.ApplyCooldown(id, days);
    }

    internal void ResetToDefaults()
    {
        disabledEvents.Clear();
        earliestDays.Clear();
        cooldownDays.Clear();
        weights = new();
        cultivationRain = new();
        giganticMechRaid = new();
        wealthThresholds = new();
        crewAftermath.ResetToDefaults();
        legionAftermath.ResetToDefaults();
        raidStrength = new();
        useCuteTyrantEmote = false;
        allowRepeatLostAssaultTyrant = false;
        realtimeLastStand = true;
        ResetHostileMechRefitsSettings();
        StorytellerIncidentSettings.Apply();
    }

    private void ResetHostileMechRefitsSettings()
    {
        hostileRefits = new();
        // 本体禁用强化时保持原有联动，恢复配置不会重新锁定已解锁的正常世界。
        MoreEventsMod.SetHostileMechRefits(!MoreEventsMod.HostileMechRefitsAvailable || !GDSettings.ReinforceNotApply);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref disabledEvents, "disabledEvents", LookMode.Value);
        Scribe_Collections.Look(ref earliestDays, "earliestDays", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref cooldownDays, "cooldownDays", LookMode.Value, LookMode.Value);
        weights.ExposeData();
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            earliestDays ??= new();
            foreach (string id in new List<string>(earliestDays.Keys))
                SetEarliestDay(id, earliestDays[id]);
        }
        Scribe_Deep.Look(ref crewAftermath, "constructionCrew", DefaultCrewClusterStrength);
        Scribe_Deep.Look(ref legionAftermath, "passingLegion", DefaultLegionClusterStrength);
        Scribe_Deep.Look(ref cultivationRain, "cultivationRain");
        Scribe_Deep.Look(ref giganticMechRaid, "giganticMechRaid");
        Scribe_Deep.Look(ref wealthThresholds, "wealthThresholds");
        Scribe_Deep.Look(ref raidStrength, "raidStrength");
        disabledEvents ??= new();
        crewAftermath ??= new(DefaultCrewClusterStrength);
        legionAftermath ??= new(DefaultLegionClusterStrength);
        cultivationRain ??= new();
        giganticMechRaid ??= new();
        raidStrength ??= new();
        bool loadLegacyWealth = wealthThresholds == null;
        bool loadLegacyCooldown = cooldownDays == null;
        wealthThresholds ??= new();
        cooldownDays ??= new();
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            // 旧设置将建设队的财富和冷却写在建设队节点内。
            if ((loadLegacyWealth || loadLegacyCooldown) && Scribe.EnterNode("constructionCrew"))
            {
                try
                {
                    const string id = IncidentWorker_ConstructionCrew.IncidentDefName;
                    if (loadLegacyWealth)
                    {
                        float previous = EventWealthThresholds.DefaultFor(id);
                        Scribe_Values.Look(ref previous, "minimumWealth", previous);
                        wealthThresholds.Set(id, previous);
                    }
                    if (loadLegacyCooldown)
                    {
                        float previous = -1f;
                        Scribe_Values.Look(ref previous, "cooldownDays", -1f);
                        if (previous >= 0f)
                            cooldownDays[id] = previous;
                    }
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            // 此时 Def 尚未完成加载；舍弃非法覆盖值即可在运行时采用对应默认值。
            foreach (var (id, days) in new Dictionary<string, float>(cooldownDays))
            {
                if (float.IsFinite(days))
                    cooldownDays[id] = System.Math.Clamp(days, 0f, MaximumDays);
                else
                    cooldownDays.Remove(id);
            }
        }
        Scribe_Values.Look(ref useCuteTyrantEmote, "useCuteTyrantEmote", false);
        Scribe_Values.Look(ref allowRepeatLostAssaultTyrant, nameof(allowRepeatLostAssaultTyrant), false);
        Scribe_Values.Look(ref realtimeLastStand, "realtimeLastStand", true);
        Scribe_Values.Look(ref enableHostileMechRefits, "enableHostileMechRefits", true);
        Scribe_Deep.Look(ref hostileRefits, "hostileRefits");
        if (Scribe.mode == LoadSaveMode.LoadingVars && hostileRefits == null)
        {
            hostileRefits = new();
            LoadLegacyRefitMode("enableHostileTyrantArmor", HostileMechRefitPool.TyrantArmorId);
            LoadLegacyRefitMode("enableHostileMarchRampart", HostileMechRefitPool.MarchRampartId);
            LoadLegacyRefitMode("enableHostileCentipedeCharger", HostileMechRefitPool.CentipedeChargerId);
            LoadLegacyRefitMode("enableHostileCentipedeAntenna", HostileMechRefitPool.CentipedeAntennaId);
        }
    }

    private void LoadLegacyRefitMode(string key, string id)
    {
        bool enabled = true;
        Scribe_Values.Look(ref enabled, key, true);
        if (!enabled)
            hostileRefits.SetMode(id, RefitMode.Disabled);
    }
}
