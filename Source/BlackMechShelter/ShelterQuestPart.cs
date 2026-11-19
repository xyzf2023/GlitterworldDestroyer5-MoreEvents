using System.Collections.Generic;
using GD3;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace xyzf.GD5ME.BlackMechShelter;

public sealed class ShelterQuestPart : QuestPartActivable
{
    private const int StayTicks = 2 * GenDate.TicksPerDay;
    private const int WaveInterval = 6 * GenDate.TicksPerHour;

    public Pawn visitor;
    public MapParent mapParent;
    public int tier;
    public float basePoints;
    public int firstRaidDelay;
    public string successSignal;
    public string failSignal;

    private int arrivedAt = -1;
    private int wavesSent;
    private int failedAttempts;
    private int nextRaidAt;
    private bool departing;
    private bool leftMap;

    private string VisitorTag => $"Quest{quest.id}.ShelterGuest";
    private static readonly CachedTexture AvoidIcon = new("GD5ME/UI/Commands/BlackMechShelter/AvoidCombat");
    private static readonly CachedTexture FightIcon = new("GD5ME/UI/Commands/BlackMechShelter/FightBack");

    public override bool QuestPartReserves(Pawn p) => p == visitor && !quest.Historical;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (visitor?.Spawned == true)
                yield return visitor;
            else if (mapParent?.HasMap == true)
                yield return mapParent;
        }
    }

    public override string ExpiryInfoPart => !quest.Historical && State == QuestPartState.Enabled && arrivedAt >= 0 && !departing
        ? "GuestsDepartsIn".Translate().Formatted((arrivedAt + StayTicks - Find.TickManager.TicksGame).ToStringTicksToPeriod())
        : null;

    internal static bool TryFindEntry(Map map, out IntVec3 entry)
    {
        entry = IntVec3.Invalid;
        return map != null && !map.Disposed && map.CanEverExit
            && RCellFinder.TryFindRandomPawnEntryCell(out entry, map, CellFinder.EdgeRoadChance_Neutral,
                extraValidator: c => c.Standable(map) && c.GetFirstPawn(map) == null);
    }

    internal static bool IsSheltered(Pawn pawn) => pawn?.Spawned == true && ShelterBehavior.IsSheltering(pawn);

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        Map map = mapParent?.Map;
        if (visitor == null || visitor.Dead || visitor.Spawned || visitor.Discarded
            || visitor.Faction?.def != GDDefOf.BlackMechanoid || visitor.HostileTo(Faction.OfPlayer)
            || !ShelterRaids.CanUseMap(map) || !TryFindEntry(map, out IntVec3 entry) || !ShelterInjuries.Apply(visitor))
        {
            EndUnavailable("GD5ME_ShelterArrivalUnavailable");
            return;
        }

        // 沿用原版步行入图，以当前地图验证过的边缘格为起点；成功生成后才开始庇护计时。
        GenSpawn.Spawn(visitor, entry, map, Rot4.FromAngleFlat((map.Center - entry).AngleFlat));
        if (!visitor.Spawned || visitor.Map != map || !ShelterBehavior.Start(visitor))
        {
            EndUnavailable("GD5ME_ShelterArrivalUnavailable");
            return;
        }

        QuestUtility.AddQuestTag(ref visitor.questTags, VisitorTag);
        if (visitor.TryGetComp<CompBlackFaction>() is { } blackFaction)
            blackFaction.inMission = true;
        arrivedAt = Find.TickManager.TicksGame;
        nextRaidAt = arrivedAt + firstRaidDelay;
        Find.LetterStack.ReceiveLetter("LetterLabelPawnsArrive".Translate(),
            "LetterPawnsArrive".Translate(visitor.LabelShortCap), LetterDefOf.PositiveEvent, visitor, quest: quest);
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        if (signal.tag == VisitorTag + ".LeftMap")
            leftMap = true;
    }

    public override void QuestPartTick()
    {
        if (visitor == null || visitor.Dead || visitor.Destroyed)
        {
            Finish(failSignal);
            return;
        }
        if (mapParent?.HasMap != true || mapParent.Map.Disposed)
        {
            EndUnavailable("GD5ME_ShelterMapUnavailable");
            return;
        }
        if (leftMap)
        {
            Finish(departing && visitor.Faction?.def == GDDefOf.BlackMechanoid && !visitor.HostileTo(Faction.OfPlayer)
                ? successSignal : failSignal);
            return;
        }
        if (visitor.Map != mapParent.Map || visitor.Faction?.def != GDDefOf.BlackMechanoid
            || visitor.HostileTo(Faction.OfPlayer) || (!departing && !IsSheltered(visitor)))
        {
            Finish(failSignal);
            return;
        }
        if (departing)
            return;

        int now = Find.TickManager.TicksGame;
        if (wavesSent < tier && now >= nextRaidAt)
        {
            bool sent;
            try
            {
                sent = ShelterRaids.TrySend(mapParent.Map, quest, visitor, wavesSent, basePoints);
            }
            catch (System.Exception exception)
            {
                // 袭击可能已部分入图，异常后不能再次派出同一波。
                Log.Error($"庇护任务 {quest.id} 派出第 {wavesSent + 1} 波机械族时发生异常：{exception}");
                EndUnavailable("GD5ME_ShelterRaidUnavailable");
                return;
            }
            if (sent)
            {
                wavesSent++;
                failedAttempts = 0;
                nextRaidAt = now + WaveInterval;
            }
            else if (++failedAttempts >= 3)
            {
                EndUnavailable("GD5ME_ShelterRaidUnavailable");
                return;
            }
            else
            {
                // 临时封边时，给同一波追兵两次重新选点的机会。
                nextRaidAt = now + GenDate.TicksPerHour / 4;
            }
        }

        if (now >= arrivedAt + StayTicks)
        {
            departing = true;
            if (!ShelterBehavior.Leave(visitor))
                EndUnavailable("GD5ME_ShelterMapUnavailable");
        }
    }

    private void Finish(string signal)
    {
        Disable();
        Find.SignalManager.SendSignal(new Signal(signal));
    }

    private void EndUnavailable(string reasonKey)
    {
        Disable();
        Messages.Message(reasonKey.Translate(), MessageTypeDefOf.NeutralEvent, historical: true);
        quest.End(QuestEndOutcome.Unknown);
    }

    public override IEnumerable<Gizmo> ExtraGizmos(ISelectable target)
    {
        if (target != visitor || departing || !IsSheltered(visitor))
            yield break;

        bool combat = ShelterBehavior.IsCombat(visitor);
        yield return new Command_Action
        {
            defaultLabel = (combat ? "GD5ME_ShelterFight" : "GD5ME_ShelterAvoid").Translate(),
            defaultDesc = (combat ? "GD5ME_ShelterFightDesc" : "GD5ME_ShelterAvoidDesc").Translate(),
            icon = combat ? FightIcon.Texture : AvoidIcon.Texture,
            action = () => ShelterBehavior.SetCombat(visitor, !combat)
        };
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (visitor == null)
            return;

        visitor.questTags?.Remove(VisitorTag);
        if (visitor.TryGetComp<CompBlackFaction>() is { } blackFaction)
            blackFaction.inMission = false;
        if (visitor.Dead || !visitor.Spawned)
            return;

        if (IsSheltered(visitor))
            ShelterBehavior.Leave(visitor);
        else if (visitor.GetLord() == null && visitor.Faction != null)
            LordMaker.MakeNewLord(visitor.Faction, new LordJob_ExitMapBest(LocomotionUrgency.Walk), visitor.Map, new[] { visitor });
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref visitor, "visitor");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref tier, "tier");
        Scribe_Values.Look(ref basePoints, "basePoints");
        Scribe_Values.Look(ref firstRaidDelay, "firstRaidDelay");
        Scribe_Values.Look(ref successSignal, "successSignal");
        Scribe_Values.Look(ref failSignal, "failSignal");
        Scribe_Values.Look(ref arrivedAt, "arrivedAt", -1);
        Scribe_Values.Look(ref wavesSent, "wavesSent");
        Scribe_Values.Look(ref failedAttempts, "failedAttempts");
        Scribe_Values.Look(ref nextRaidAt, "nextRaidAt", arrivedAt + firstRaidDelay + wavesSent * WaveInterval);
        Scribe_Values.Look(ref departing, "departing");
        Scribe_Values.Look(ref leftMap, "leftMap");
    }
}
