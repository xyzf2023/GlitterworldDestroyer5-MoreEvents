using Verse;
using xyzf.GD5ME.Settings;

namespace xyzf.GD5ME.GiganticMechRaid;

public sealed class GiganticMechRaidSettings : IExposable
{
    private sealed class MechOption(string defName, string labelKey, string saveKey, bool defaultEnabled)
    {
        internal readonly string DefName = defName;
        internal readonly string LabelKey = labelKey;
        internal readonly string SaveKey = saveKey;
        internal readonly bool DefaultEnabled = defaultEnabled;
        internal bool Enabled = defaultEnabled;

        internal PawnKindDef AvailableKind => Enabled ? DefDatabase<PawnKindDef>.GetNamedSilentFail(DefName) : null;
    }

    private readonly MechOption[] options =
    [
        new("Mech_BigApocriton", "GD5ME_GiganticMechBigApocriton", "bigApocriton", true),
        new("Mech_BigWarqueen", "GD5ME_GiganticMechBigWarqueen", "bigWarqueen", true),
        new("Mech_BigFirefly", "GD5ME_GiganticMechBigFirefly", "bigFirefly", true),
        new("Mech_BigCenturion", "GD5ME_GiganticMechBigCenturion", "bigCenturion", true),
        new("Mech_BigDiabolus", "GD5ME_GiganticMechBigDiabolus", "bigDiabolus", false)
    ];

    internal bool HasAvailableCandidates()
    {
        foreach (MechOption option in options)
            if (option.AvailableKind != null)
                return true;
        return false;
    }

    internal PawnKindDef RandomAvailableCandidate()
    {
        int count = 0;
        foreach (MechOption option in options)
            if (option.AvailableKind != null)
                count++;
        if (count == 0)
            return null;

        int index = Rand.Range(0, count);
        foreach (MechOption option in options)
        {
            PawnKindDef kind = option.AvailableKind;
            if (kind != null && index-- == 0)
                return kind;
        }
        return null;
    }

    internal void Draw(EventSettingsListing ui)
    {
        ui.Section("GD5ME_GiganticMechCandidates".Translate());
        foreach (MechOption option in options)
            ui.Check(option.LabelKey.Translate(), ref option.Enabled);
    }

    public void ExposeData()
    {
        foreach (MechOption option in options)
            Scribe_Values.Look(ref option.Enabled, option.SaveKey, option.DefaultEnabled);
    }
}
