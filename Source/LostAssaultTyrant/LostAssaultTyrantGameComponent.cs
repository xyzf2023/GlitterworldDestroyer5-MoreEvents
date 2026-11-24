using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

public sealed class LostAssaultTyrantGameComponent : GameComponent
{
    private bool hasOccurred;

    public LostAssaultTyrantGameComponent(Game game)
    {
    }

    internal bool CanStartNaturally => !hasOccurred || MoreEventsMod.AllowRepeatLostAssaultTyrant;

    internal void MarkOccurred() => hasOccurred = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref hasOccurred, "hasOccurred");
    }
}
