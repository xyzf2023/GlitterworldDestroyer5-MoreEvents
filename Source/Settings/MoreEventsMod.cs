using UnityEngine;
using Verse;

namespace xyzf.GD5ME;

public sealed class MoreEventsMod : Mod
{
    private static MoreEventsSettings settings;

    public static bool UseCuteTyrantEmote => settings != null && settings.useCuteTyrantEmote;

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
        listing.End();
    }
}

public sealed class MoreEventsSettings : ModSettings
{
    public bool useCuteTyrantEmote;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref useCuteTyrantEmote, "useCuteTyrantEmote", false);
    }
}
