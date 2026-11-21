using GD3;
using UnityEngine;
using Verse;
using xyzf.GD5ME.HostileMechRefits;

namespace xyzf.GD5ME;

public sealed class MoreEventsMod : Mod
{
    private static MoreEventsSettings settings;

    internal static bool HostileMechRefitsAvailable { get; } = ModsConfig.IsActive("qiuci.gd5.expansion");
    internal static bool EnableHostileMechRefits => HostileMechRefitsAvailable && settings?.enableHostileMechRefits == true;
    public static bool UseCuteTyrantEmote => settings != null && settings.useCuteTyrantEmote;
    internal static bool UseRealtimeLastStand => settings?.realtimeLastStand == true;
    public static bool EnableHostileTyrantArmor => settings?.enableHostileTyrantArmor ?? true;
    internal static bool EnableHostileMarchRampart => settings?.enableHostileMarchRampart ?? true;
    internal static bool EnableHostileCentipedeCharger => settings?.enableHostileCentipedeCharger ?? true;
    internal static bool EnableHostileCentipedeAntenna => settings?.enableHostileCentipedeAntenna ?? true;

    public MoreEventsMod(ModContentPack content) : base(content)
    {
        settings = GetSettings<MoreEventsSettings>();
    }

    public override string SettingsCategory()
    {
        return "More Events";
    }

    public override void DoSettingsWindowContents(Rect inRect)
    {
        Listing_Standard listing = new Listing_Standard();
        listing.Begin(inRect);
        listing.CheckboxLabeled("GD5ME_UseCuteTyrantEmote".Translate(), ref settings.useCuteTyrantEmote);
        listing.CheckboxLabeled("GD5ME_RealtimeLastStand".Translate(), ref settings.realtimeLastStand);
        if (HostileMechRefitsAvailable)
            DrawHostileMechRefitSetting(listing);
        listing.End();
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

    private static void DrawHostileMechRefitSetting(Listing_Standard listing)
    {
        string label = "GD5ME_EnableHostileMechRefits".Translate();
        if (GDSettings.ReinforceNotApply)
        {
            Rect rect = listing.GetRect(Mathf.Max(24f, Text.CalcHeight(label, listing.ColumnWidth)));
            Color previousColor = GUI.color;
            GUI.color = Widgets.InactiveColor;
            Widgets.CheckboxLabeled(rect, label, ref settings.enableHostileMechRefits, disabled: true);
            GUI.color = previousColor;
            TooltipHandler.TipRegion(rect, "GD5ME_HostileMechRefitsDisabledByBase".Translate());
            return;
        }

        bool wasEnabled = settings.enableHostileMechRefits;
        listing.CheckboxLabeled(label, ref settings.enableHostileMechRefits);
        if (wasEnabled && !settings.enableHostileMechRefits)
            HostileMechRefitWorld.ResetCurrentUnlock();
    }
}

public sealed class MoreEventsSettings : ModSettings
{
    public bool useCuteTyrantEmote;
    public bool realtimeLastStand = true;
    public bool enableHostileMechRefits = true;
    public bool enableHostileTyrantArmor = true;
    public bool enableHostileMarchRampart = true;
    public bool enableHostileCentipedeCharger = true;
    public bool enableHostileCentipedeAntenna = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref useCuteTyrantEmote, "useCuteTyrantEmote", false);
        Scribe_Values.Look(ref realtimeLastStand, "realtimeLastStand", true);
        Scribe_Values.Look(ref enableHostileMechRefits, "enableHostileMechRefits", true);
        // 专属改件只在配置文件中设置，保留默认值以便直接编辑。
        Scribe_Values.Look(ref enableHostileTyrantArmor, nameof(enableHostileTyrantArmor), true, forceSave: true);
        Scribe_Values.Look(ref enableHostileMarchRampart, nameof(enableHostileMarchRampart), true, forceSave: true);
        Scribe_Values.Look(ref enableHostileCentipedeCharger, nameof(enableHostileCentipedeCharger), true, forceSave: true);
        Scribe_Values.Look(ref enableHostileCentipedeAntenna, nameof(enableHostileCentipedeAntenna), true, forceSave: true);
    }
}
