using RimWorld;
using RimWorld.Planet;
using Verse;

namespace xyzf.GD5ME.LastStand;

public sealed class LastStandQuestCooldown : WorldComponent
{
    private const int CooldownTicks = 60 * GenDate.TicksPerDay;
    private int lastTriggeredTick = -1;

    public LastStandQuestCooldown(World world) : base(world) { }

    internal bool IsCoolingDown => lastTriggeredTick >= 0 && Find.TickManager.TicksGame - lastTriggeredTick < CooldownTicks;

    internal void MarkTriggered() => lastTriggeredTick = Find.TickManager.TicksGame;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lastTriggeredTick, "lastTriggeredTick", -1);
    }
}
