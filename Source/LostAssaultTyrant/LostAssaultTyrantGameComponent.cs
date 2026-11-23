using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

public sealed class LostAssaultTyrantGameComponent : GameComponent
{
    private bool starting;
    private bool hasOccurred;

    public LostAssaultTyrantGameComponent(Game game)
    {
    }

    internal bool CanStartNaturally => !starting && (!hasOccurred || MoreEventsMod.AllowRepeatLostAssaultTyrant);

    internal bool TryBegin(bool debug)
    {
        if (debug ? starting : !CanStartNaturally)
        {
            return false;
        }

        starting = true;
        return true;
    }

    internal void End(bool consumed)
    {
        hasOccurred |= consumed;
        starting = false;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref hasOccurred, "hasOccurred");
    }
}
