using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.SoulReturn;

public sealed class SoulReturnQuestPart : QuestPartActivable
{
    private static readonly CachedTexture DeliverIcon = new("UI/Buttons/ScytherCorpseLend");

    public MapParent mapParent;
    public string acceptSignal;
    public string successSignal;
    public string failSignal;
    public Corpse offerCorpse;

    private List<Corpse> pendingCorpses;
    private int lastEmptyOfferCheckTick = -1;

    public SoulReturnQuestPart() => signalListenMode = SignalListenMode.OngoingOrNotYetAccepted;

    internal static bool IsEligibleCorpse(Corpse corpse) =>
        corpse is { Destroyed: false, InnerPawn: { Dead: true, Faction: { } faction } pawn }
        && faction.def == GDDefOf.BlackMechanoid
        && (pawn.def == GDDefOf.Mech_BlackScyther?.race || pawn.def == GDDefOf.Mech_BlackLancer?.race);

    internal static List<Corpse> CollectCorpses(Map map)
    {
        List<Corpse> corpses = new();
        if (map is { Disposed: false })
        {
            // 原版递归遍历包含搬运、库存和地图容器。用实际所属地图排除轨道贸易库存等对象。
            ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForGroup(ThingRequestGroup.Corpse),
                corpses, allowUnreal: false);
            for (int i = corpses.Count - 1; i >= 0; i--)
            {
                Corpse corpse = corpses[i];
                if (!IsEligibleCorpse(corpse) || corpse.MapHeld != map)
                    corpses.RemoveAt(i);
            }
        }
        return corpses;
    }

    internal bool HasOfferCorpses()
    {
        Map map = mapParent?.Map;
        if (map is not { Disposed: false })
            return false;
        if (IsEligibleCorpse(offerCorpse) && offerCorpse.MapHeld == map)
            return true;

        int now = Find.TickManager.TicksGame;
        if (lastEmptyOfferCheckTick == now)
            return false;

        // 待接取时只保留一具候选，接取信号到达后才收齐并锁定任务目标。
        List<Corpse> corpses = CollectCorpses(map);
        offerCorpse = corpses.Count > 0 ? corpses[0] : null;
        if (offerCorpse == null)
            lastEmptyOfferCheckTick = now;
        return offerCorpse != null;
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        if (signal.tag != acceptSignal || quest.State != QuestState.Ongoing || !pendingCorpses.NullOrEmpty())
            return;

        offerCorpse = null;
        pendingCorpses = CollectCorpses(mapParent?.Map);
        mapParent = null;
        if (pendingCorpses.Count == 0)
            EndOffer();
    }

    public override void QuestPartTick()
    {
        // 搬运与暂存可能改变遗体位置。平时每 60 刻核对一次，接取或交付时立即复核。
        if (Find.TickManager.TicksGame % 60 != 0)
            return;
        if (quest.State == QuestState.NotYetAccepted)
        {
            if (!HasOfferCorpses())
                EndOffer();
        }
        else if (HasLostCorpse())
        {
            Fail();
        }
    }

    public override IEnumerable<Gizmo> ExtraGizmos(ISelectable target)
    {
        if (target is not Corpse corpse || !TryGetDeliverySite(corpse, out _, out _))
            return System.Array.Empty<Gizmo>();

        return Gen.YieldSingle<Gizmo>(new Command_Action
        {
            defaultLabel = "GD5ME_SoulReturnDeliver".Translate(),
            defaultDesc = "GD5ME_SoulReturnDeliverDesc".Translate(),
            icon = DeliverIcon.Texture,
            groupable = false,
            action = () => Deliver(corpse)
        });
    }

    private bool TryGetDeliverySite(Corpse corpse, out Map map, out IntVec3 position)
    {
        map = null;
        position = IntVec3.Invalid;
        if (quest.State != QuestState.Ongoing || State != QuestPartState.Enabled
            || pendingCorpses?.Contains(corpse) != true || !CorpseIntact(corpse))
            return false;

        map = corpse.MapHeld;
        position = corpse.PositionHeld;
        return map is { Disposed: false } && position.InBounds(map);
    }

    private static bool CorpseIntact(Corpse corpse) =>
        corpse is { Destroyed: false, InnerPawn.Dead: true } && corpse.MapHeld?.Disposed != true;

    private bool HasLostCorpse()
    {
        if (pendingCorpses.NullOrEmpty())
            return true;
        for (int i = 0; i < pendingCorpses.Count; i++)
        {
            if (!CorpseIntact(pendingCorpses[i]))
                return true;
        }
        return false;
    }

    private void Deliver(Corpse corpse)
    {
        if (!TryGetDeliverySite(corpse, out Map map, out IntVec3 position))
            return;
        if (HasLostCorpse())
        {
            Fail();
            return;
        }

        corpse.Destroy(DestroyMode.Vanish);
        if (!corpse.Destroyed || quest.Historical)
            return;

        pendingCorpses.Remove(corpse);
        TargetInfo deliveryCell = new(position, map);
        if (!map.Disposed)
        {
            EffecterDefOf.Skip_Entry?.SpawnMaintained(position, map);
            SoundDefOf.Psycast_Skip_Entry?.PlayOneShot(deliveryCell);
        }
        if (pendingCorpses.Count != 0)
            return;

        Disable();
        Find.LetterStack.ReceiveLetter("GD5ME_SoulReturnFollowUpLabel".Translate(),
            "GD5ME_SoulReturnFollowUpText".Translate(), LetterDefOf.NeutralEvent,
            delayTicks: Rand.RangeInclusive(GenDate.TicksPerDay, 3 * GenDate.TicksPerDay));
        Find.SignalManager.SendSignal(new Signal(successSignal, deliveryCell.Named("DELIVERY_CELL")));
    }

    private void Fail()
    {
        Disable();
        Find.SignalManager.SendSignal(new Signal(failSignal));
    }

    private void EndOffer()
    {
        Disable();
        quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        offerCorpse = null;
        pendingCorpses = null;
        mapParent = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref acceptSignal, "acceptSignal");
        Scribe_Values.Look(ref successSignal, "successSignal");
        Scribe_Values.Look(ref failSignal, "failSignal");
        Scribe_References.Look(ref offerCorpse, "offerCorpse");
        Scribe_Collections.Look(ref pendingCorpses, "pendingCorpses", LookMode.Reference);
    }
}

public sealed class SoulReturnAcceptance : QuestPart_RequirementsToAccept
{
    public override AcceptanceReport CanAccept() => quest.GetFirstPartOfType<SoulReturnQuestPart>()?.HasOfferCorpses() == true
        ? AcceptanceReport.WasAccepted
        : new AcceptanceReport("GD5ME_SoulReturnNoCorpses".Translate());
}
