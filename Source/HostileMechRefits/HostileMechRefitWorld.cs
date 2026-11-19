using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class HostileMechRefitWorld : WorldComponent
{
    private const int WealthCheckInterval = 30000;
    private const float UnlockWealth = 2000000f;

    private bool unlocked;

    public bool Unlocked => unlocked && MoreEventsMod.EnableHostileMechRefits;

    public HostileMechRefitWorld(World world) : base(world)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref unlocked, "unlocked");
        if (Scribe.mode == LoadSaveMode.LoadingVars && !MoreEventsMod.EnableHostileMechRefits)
            unlocked = false;
    }

    public override void WorldComponentTick()
    {
        if (unlocked || !MoreEventsMod.EnableHostileMechRefits
            || !GenTicks.IsTickInterval(WealthCheckInterval))
            return;

        if (WealthUtility.PlayerWealth >= UnlockWealth)
        {
            unlocked = true;
            Find.LetterStack.ReceiveLetter("GD5ME_HostileMechRefitsUnlockedLabel".Translate(),
                "GD5ME_HostileMechRefitsUnlockedText".Translate(), LetterDefOf.NeutralEvent);
        }
    }

    internal static void ResetCurrentUnlock()
    {
        HostileMechRefitWorld component = Current.Game?.World?.GetComponent<HostileMechRefitWorld>();
        if (component != null)
            component.unlocked = false;
    }

    [DebugAction("闪毁5-更多事件", "重置额外机械族强化状态")]
    private static DebugActionNode DebugResetUnlock() => new DebugActionNode
    {
        action = ResetCurrentUnlock,
        visibilityGetter = () => MoreEventsMod.HostileMechRefitsAvailable
    };
}
