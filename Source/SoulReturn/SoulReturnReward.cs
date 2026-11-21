using GD3;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace xyzf.GD5ME.SoulReturn;

internal static class SoulReturnReward
{
    internal static bool Available => GDDefOf.Plant_PeaceLily is { category: ThingCategory.Plant, plant: not null };

    internal static void AddToQuest(Quest quest, Map sourceMap, string successSignal)
    {
        Plant lily = (Plant)ThingMaker.MakeThing(GDDefOf.Plant_PeaceLily);
        lily.Growth = 1f;

        QuestPart_Choice.Choice choice = new();
        choice.rewards.Add(new Reward_Items { items = [lily] });
        quest.RewardChoice(Gen.YieldSingle(choice), successSignal);

        SoulReturnRewardPods pods = new()
        {
            inSignal = successSignal,
            mapParent = sourceMap.IsPlayerHome ? sourceMap.Parent : null,
            Things = Gen.YieldSingle<Thing>(lily),
            useTradeDropSpot = true,
            sendStandardLetter = false
        };
        quest.AddPart(pods);
        choice.questParts.Add(pods);
    }
}

public sealed class SoulReturnRewardPods : QuestPart_DropPods
{
    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag != inSignal)
            return;

        // 在临时战场交付时把百合送回殖民地；没有殖民地时送至实际交付地图。
        if (mapParent?.Map is not { IsPlayerHome: true })
        {
            signal.args.TryGetArg("DELIVERY_CELL", out TargetInfo deliveryCell);
            mapParent = Find.AnyPlayerHomeMap?.Parent ?? deliveryCell.Map?.Parent;
        }
        base.Notify_QuestSignalReceived(signal);
    }
}
