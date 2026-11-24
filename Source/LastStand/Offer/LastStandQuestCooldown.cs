using RimWorld.Planet;
using Verse;
using xyzf.GD5ME.BlackMechShelter;

namespace xyzf.GD5ME.LastStand;

public sealed class LastStandQuestCooldown : WorldComponent
{
    // 沿用存档中的组件类型和背水一战时间戳，另行记录庇护任务。
    private int lastTriggeredTick = -1;
    private int lastShelterOfferTick = -1;

    public LastStandQuestCooldown(World world) : base(world) { }

    internal bool IsLastStandCoolingDown => MoreEventsMod.IsQuestCoolingDown(QuestNode_Root_LastStand.DefName, lastTriggeredTick);
    internal bool IsShelterCoolingDown => MoreEventsMod.IsQuestCoolingDown(QuestNode_Root_BlackMechShelter.DefName, lastShelterOfferTick);

    internal void MarkLastStandOffered() => lastTriggeredTick = Find.TickManager.TicksGame;
    internal void MarkShelterOffered() => lastShelterOfferTick = Find.TickManager.TicksGame;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lastTriggeredTick, "lastTriggeredTick", -1);
        Scribe_Values.Look(ref lastShelterOfferTick, nameof(lastShelterOfferTick), -1);
    }
}
