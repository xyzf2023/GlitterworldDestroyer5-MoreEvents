using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;
using xyzf.GD5ME.Settings;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class HostileMechRefitWorld : WorldComponent
{
    private const int WealthCheckInterval = 30000;

    private static HostileMechRefitWorld currentInstance;
    private static Game trackedGame;

    private bool unlocked;

    public bool Unlocked => unlocked && MoreEventsMod.EnableHostileMechRefits;

    internal static HostileMechRefitWorld Current
    {
        get
        {
            Game game = Verse.Current.Game;
            if (game == null)
                return null;
            if (ReferenceEquals(trackedGame, game) && currentInstance != null)
                return currentInstance;

            trackedGame = game;
            currentInstance = game.World?.GetComponent<HostileMechRefitWorld>();
            return currentInstance;
        }
    }

    internal static void ClearSessionCache()
    {
        currentInstance = null;
        trackedGame = null;
    }

    public HostileMechRefitWorld(World world) : base(world)
    {
        trackedGame = Verse.Current.Game;
        currentInstance = this;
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
        const string eventId = EventWealthThresholds.HostileRefits;
        if (unlocked || !MoreEventsMod.EnableHostileMechRefits
            || !GenTicks.IsTickInterval(WealthCheckInterval)
            || !MoreEventsMod.MeetsEarliestDay(eventId))
            return;

        float threshold = MoreEventsMod.GetWealthThreshold(eventId);
        if (WealthUtility.PlayerWealth >= threshold)
        {
            unlocked = true;
            Find.LetterStack.ReceiveLetter("GD5ME_HostileMechRefitsUnlockedLabel".Translate(),
                "GD5ME_HostileMechRefitsUnlockedText".Translate(threshold.ToStringMoney()), LetterDefOf.NeutralEvent);
        }
    }

    internal static void ResetCurrentUnlock()
    {
        HostileMechRefitWorld component = Current;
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
