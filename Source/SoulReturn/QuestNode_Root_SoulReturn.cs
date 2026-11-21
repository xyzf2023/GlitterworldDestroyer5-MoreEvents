using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace xyzf.GD5ME.SoulReturn;

public sealed class QuestNode_Root_SoulReturn : QuestNode
{
    internal const string DefName = "GD5ME_SoulReturn";
    internal const string MapKey = "soulReturnMap";
    internal const string CorpseKey = "soulReturnCorpse";

    private static bool HasSource(Map map, Corpse corpse) =>
        map is { Disposed: false, Parent: not null } && corpse?.MapHeld == map
        && SoulReturnQuestPart.IsEligibleCorpse(corpse) && SoulReturnReward.Available;

    protected override bool TestRunInt(Slate slate) =>
        HasSource(slate.Get<Map>(MapKey), slate.Get<Corpse>(CorpseKey));

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>(MapKey);
        Corpse corpse = slate.Get<Corpse>(CorpseKey);
        if (!HasSource(map, corpse))
        {
            quest.hidden = true;
            quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            return;
        }

        slate.Set("map", map);
        slate.Set("mapParent", map.Parent);
        var colonists = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers
            .Where(pawn => !pawn.IsSlave);
        Pawn recipient = ModsConfig.IdeologyActive
            ? colonists.FirstOrDefault(pawn => pawn.Ideo?.GetRole(pawn)?.def.leaderRole == true)
            : null;
        recipient ??= colonists.RandomElementWithFallback();
        slate.Set("soulReturnRecipientName", recipient?.LabelShort ?? Faction.OfPlayer.Name);

        string success = QuestGen.GenerateNewSignal("SoulReturnDelivered");
        string failure = QuestGen.GenerateNewSignal("SoulReturnLost");
        quest.AddPart(new SoulReturnQuestPart
        {
            mapParent = map.Parent,
            offerCorpse = corpse,
            inSignalEnable = quest.AddedSignal,
            acceptSignal = slate.Get<string>("inSignal"),
            successSignal = success,
            failSignal = failure
        });
        quest.AddPart(new SoulReturnAcceptance());
        SoulReturnReward.AddToQuest(quest, map, success);
        quest.Letter(LetterDefOf.PositiveEvent, inSignal: success,
            label: "[successLetterLabel]", text: "[successLetterText]");
        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: false);
        quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true, playSound: true);
        quest.End(QuestEndOutcome.InvalidPreAcceptance, inSignal: "mapParent.MapRemoved",
            signalListenMode: QuestPart.SignalListenMode.NotYetAcceptedOnly);
    }
}
