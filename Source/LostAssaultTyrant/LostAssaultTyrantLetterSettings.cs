using RimWorld;
using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

public sealed class LostAssaultTyrantLetterSettings : DefModExtension
{
    [MustTranslate]
    public string approachLetterLabel;

    [MustTranslate]
    public string approachLetterText;

    [MustTranslate]
    public string departureLetterLabel;

    [MustTranslate]
    public string departureLetterText;

    internal bool IsValid => !approachLetterLabel.NullOrEmpty() && !approachLetterText.NullOrEmpty()
        && !departureLetterLabel.NullOrEmpty() && !departureLetterText.NullOrEmpty();

    internal static LostAssaultTyrantLetterSettings Get()
    {
        return DefDatabase<IncidentDef>.GetNamedSilentFail(IncidentWorker_LostAssaultTyrant.IncidentDefName)
            ?.GetModExtension<LostAssaultTyrantLetterSettings>();
    }
}
