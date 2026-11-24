using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using RimWorld.Planet;
using Verse;
using xyzf.GD5ME.SoulReturn;

namespace xyzf.GD5ME.LastStand;

public sealed partial class LastStandQuestPart : QuestPartActivable
{
    internal const int WaveInterval = 3 * GenDate.TicksPerHour;
    internal const int Deadline = 12 * GenDate.TicksPerHour;

    public LastStandSite site;
    public int startedAt;
    public int seed;
    internal bool recordOfferForCooldown;
    internal string timeoutSignal, bothSurvivedSignal, oneSurvivedSignal, allLostSignal, hostileSignal;

    private readonly List<PawnKindDef>[] rosters = new List<PawnKindDef>[LastStandForces.TotalGroupCount];
    private List<int> waveRosterEnds;
    private Pawn scyther, lancer;
    private bool entered, withdrawing, scytherEscaped, lancerEscaped;
    private int nextWave = 1;
    private int cachedQuestId = -1;
    private string scytherTag, lancerTag, scytherLeftSignal, lancerLeftSignal;
    private int cachedAlertBucket = int.MinValue;
    private string cachedAlertLabel;

    private string ScytherTag
    {
        get { EnsureSignalsCached(); return scytherTag; }
    }

    private string LancerTag
    {
        get { EnsureSignalsCached(); return lancerTag; }
    }

    private void EnsureSignalsCached()
    {
        if (cachedQuestId == quest.id)
            return;
        cachedQuestId = quest.id;
        scytherTag = $"Quest{quest.id}.LastStandScyther";
        lancerTag = $"Quest{quest.id}.LastStandLancer";
        scytherLeftSignal = scytherTag + ".LeftMap";
        lancerLeftSignal = lancerTag + ".LeftMap";
    }

    internal string RaidArrivedSignal => $"Quest{quest.id}.LastStandRaidArrived";
    internal string FinalRaidArrivedSignal => $"Quest{quest.id}.LastStandFinalRaidArrived";
    internal string DefenderDiedSignal => $"Quest{quest.id}.LastStandDefenderDied";
    private int Elapsed => Find.TickManager.TicksGame - startedAt;
    private int NextWaveElapsedTicks => nextWave * WaveInterval;

    internal bool PrepareRosters()
    {
        int index = 0;
        waveRosterEnds = new List<int>(LastStandForces.FinalWave + 1);
        for (int wave = 0; wave <= LastStandForces.FinalWave; wave++)
        {
            for (int team = 0; team < LastStandForces.GroupCount(wave); team++)
            {
                var kinds = LastStandForces.MakeRoster(Faction.OfMechanoids, seed, wave, team);
                if (kinds.NullOrEmpty())
                {
                    Log.Error($"[GD5ME] 背水一战未能生成队伍名单：第 {wave} 波的第 {team + 1} 队没有生成机体。");
                    return false;
                }
                rosters[index++] = kinds;
            }
            waveRosterEnds.Add(index);
        }
        return true;
    }

    internal ArraySegment<List<PawnKindDef>> TeamsForWave(int wave)
    {
        int start = wave == 0 ? 0 : waveRosterEnds[wave - 1];
        return new ArraySegment<List<PawnKindDef>>(rosters, start, waveRosterEnds[wave] - start);
    }

    internal void EnterMap(Map map)
    {
        if (realtime || entered || State != QuestPartState.Enabled || quest.Historical)
            return;
        int elapsed = Elapsed;
        if (elapsed >= Deadline)
        {
            Finish(QuestEndOutcome.Fail, timeoutSignal);
            return;
        }
        if (BlackHiveHostile())
        {
            Finish(QuestEndOutcome.Fail, hostileSignal);
            return;
        }

        if (!LastStandBattlefield.Start(map, this, elapsed, out scyther, out lancer))
        {
            EndUnavailable("无法布置初次进场的战场。");
            return;
        }
        entered = true;
        nextWave = elapsed / WaveInterval + 1;
        QuestUtility.AddQuestTag(ref scyther.questTags, ScytherTag);
        QuestUtility.AddQuestTag(ref lancer.questTags, LancerTag);
        // 进图就记录重组条件被阻止，覆盖第一次世界对象刻前两台机体已阵亡的情况。
        site.GetComponent<FormCaravanComp>()?.CompTickInterval(0);
        CheckSurvivors();
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site is { Spawned: true })
                yield return site;
        }
    }

    public override string ExpiryInfoPart => !realtime && !quest.Historical && Elapsed < Deadline
        ? (entered ? "GuestsDepartsIn" : "WorldObjectTimeout").Translate((Deadline - Elapsed).ToStringTicksToPeriod())
        : null;

    public override bool AlertCritical => true;

    public override AlertReport AlertReport => State == QuestPartState.Enabled && PlayerArrived &&
        nextWave <= LastStandForces.FinalWave && site?.Map is { Disposed: false } map
        ? AlertReport.CulpritIs(new GlobalTargetInfo(map.Center, map))
        : AlertReport.Inactive;

    public override string AlertLabel
    {
        get
        {
            const int ticksPerTenthHour = GenDate.TicksPerHour / 10;
            int ticks = NextWaveElapsedTicks - Elapsed;
            int bucket = ticks < ticksPerTenthHour ? -1
                : ticks >= GenDate.TicksPerHour ? 1000 + ticks / GenDate.TicksPerHour
                : ticks / ticksPerTenthHour;
            if (bucket == cachedAlertBucket && cachedAlertLabel != null)
                return cachedAlertLabel;

            cachedAlertBucket = bucket;
            if (ticks < ticksPerTenthHour)
                return cachedAlertLabel = "GD5ME_LastStandNextWaveImminent".Translate();

            string hours = ticks >= GenDate.TicksPerHour
                ? (ticks / GenDate.TicksPerHour).ToString()
                : $"0.{ticks / ticksPerTenthHour}";
            return cachedAlertLabel = "GD5ME_LastStandNextWaveAlert".Translate(hours);
        }
    }

    public override bool QuestPartReserves(Pawn pawn) =>
        !quest.Historical && pawn != null && (pawn == scyther || pawn == lancer);

    public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
    {
        if (State != QuestPartState.Enabled || !PlayerArrived || (pawn != scyther && pawn != lancer))
            return;

        string cause = HealthUtility.GetDiedLetterText(pawn, dinfo, null).AdjustedFor(pawn);
        Find.SignalManager.SendSignal(new Signal(DefenderDiedSignal,
            pawn.LabelShort.Named("DEADPAWN"), cause.Named("CAUSE"), site.Named("SUBJECT")));
    }

    public override IEnumerable<Gizmo> ExtraGizmos(ISelectable target)
    {
        if (withdrawing || quest.Historical || !PlayerArrived)
            return Array.Empty<Gizmo>();
        return LastStandBattlefield.CombatGizmo(target, scyther, lancer) is { } gizmo
            ? Gen.YieldSingle(gizmo)
            : Array.Empty<Gizmo>();
    }

    private static bool BlackHiveHostile() => GDUtility.BlackMechanoid?.HostileTo(Faction.OfPlayer) == true;

    private static bool StillHere(Pawn pawn, Map map) =>
        pawn is { Dead: false, Destroyed: false } && pawn.MapHeld == map;

    internal static bool IsLivingBlackDefenderHere(Pawn pawn, Map map) => map != null && StillHere(pawn, map) &&
        pawn.Faction is { } faction && faction.def == GDDefOf.BlackMechanoid;

    internal bool HasLivingBlackDefenders(Map map) =>
        IsLivingBlackDefenderHere(scyther, map) || IsLivingBlackDefenderHere(lancer, map);

    protected override void Enable(SignalArgs receivedArgs)
    {
        if (realtime)
        {
            site.BackgroundTemperature = GenTemperature.GetTemperatureFromSeasonAtTile(GenTicks.TicksAbs, site.Tile);
            LastStandEnvironment.SyncSite(site);
        }
        base.Enable(receivedArgs);
        // 自动接取时，登记已成功生成战场的任务。此标志只用于本次发布。
        if (recordOfferForCooldown && !quest.hidden && quest.State == QuestState.Ongoing && site is { Spawned: true })
        {
            Find.World.GetComponent<LastStandQuestCooldown>().MarkLastStandOffered();
            recordOfferForCooldown = false;
        }
    }

    public override void QuestPartTick()
    {
        int elapsed = Elapsed;
        if ((elapsed == 0 || elapsed % 15 == 0) && BlackHiveHostile())
        {
            Finish(QuestEndOutcome.Fail, hostileSignal);
            return;
        }
        if (site is not { Spawned: true, Destroyed: false })
        {
            EndUnavailable("任务地点已丢失。");
            return;
        }
        if (realtime)
        {
            TickRealtime(elapsed);
            return;
        }
        if (!entered)
        {
            if (elapsed >= Deadline)
                Finish(QuestEndOutcome.Fail, timeoutSignal);
            else if (site.HasMap)
                EnterMap(site.Map);
            return;
        }

        Map map = site.Map;
        if (map == null)
        {
            EndUnavailable("已进入的任务地图意外移除。");
            return;
        }
        // 击杀回调发生在本体处理误伤关系之前。在紧接着的任务刻结算，以免改变这次命中的外交后果。
        if (CheckSurvivors())
            return;

        while (nextWave <= LastStandForces.FinalWave && elapsed >= NextWaveElapsedTicks)
        {
            var assault = LastStandBattlefield.Reinforce(map, seed, nextWave, TeamsForWave(nextWave), scyther, lancer);
            if (assault == null)
            {
                EndUnavailable($"第 {nextWave} 波未能进入地图。");
                return;
            }
            string signal = nextWave == LastStandForces.FinalWave ? FinalRaidArrivedSignal : RaidArrivedSignal;
            nextWave++;
            Find.SignalManager.SendSignal(new Signal(signal, new LookTargets(assault.ownedPawns).Named("SUBJECT")));
        }

        // 安全检查涉及地图上的敌对目标。到期立即检查，仍有威胁时每半秒复查。
        if (!withdrawing && elapsed >= Deadline && (elapsed - Deadline) % 30 == 0 &&
            !GenHostility.AnyHostileActiveThreatToPlayer(map, canBeFogged: true))
        {
            withdrawing = true;
            if (!BeginRetreat(scyther, map) || !BeginRetreat(lancer, map))
                EndUnavailable("幸存机体未能开始撤离。");
        }
    }

    private static bool BeginRetreat(Pawn pawn, Map map) =>
        !StillHere(pawn, map) || LastStandBattlefield.Retreat(pawn);

    protected override void ProcessQuestSignal(Signal signal)
    {
        if (!entered || quest.Historical)
            return;
        EnsureSignalsCached();
        if (signal.tag == scytherLeftSignal)
            scytherEscaped = withdrawing && scyther is { Dead: false } && scyther.Faction?.def == GDDefOf.BlackMechanoid;
        else if (signal.tag == lancerLeftSignal)
            lancerEscaped = withdrawing && lancer is { Dead: false } && lancer.Faction?.def == GDDefOf.BlackMechanoid;
        else
            return;

        // 实时地图可能还在推进最后一台机体的离场，在任务刻统一结算和回收地图。
        if (!realtime)
            CheckSurvivors();
    }

    private bool CheckSurvivors(bool resolvedBeforeArrival = false)
    {
        Map map = site?.Map;
        if (map == null || (!scytherEscaped && StillHere(scyther, map)) ||
            (!lancerEscaped && StillHere(lancer, map)))
            return false;

        int escaped = (scytherEscaped ? 1 : 0) + (lancerEscaped ? 1 : 0);
        if (realtime && (!playerArrived || resolvedBeforeArrival))
        {
            if (escaped == 0)
                Finish(QuestEndOutcome.Fail, BeforeArrivalLostSignal);
            else
                Finish(QuestEndOutcome.Unknown, escaped == 2 ? SelfRetreatBothSignal :
                    scytherEscaped ? SelfRetreatScytherSignal : SelfRetreatLancerSignal);
            return true;
        }
        string signal = escaped switch { 2 => bothSurvivedSignal, 1 => oneSurvivedSignal, _ => allLostSignal };
        Finish(escaped > 0 ? QuestEndOutcome.Success : QuestEndOutcome.Fail, signal);
        return true;
    }

    private void Finish(QuestEndOutcome outcome, string signal)
    {
        if (realtime)
            RecordOutcome(signal);
        Disable();
        if (signal == oneSurvivedSignal)
            Find.SignalManager.SendSignal(new Signal(signal, (scytherEscaped ? scyther : lancer).LabelShort.Named("SURVIVOR")));
        else
            Find.SignalManager.SendSignal(new Signal(signal));
        LastStandSite battlefield = site;
        // 原任务结算会释放守军引用，先记下这次遭遇的实际遗体。
        Corpse scytherCorpse = scyther?.Corpse;
        Corpse lancerCorpse = lancer?.Corpse;
        quest.End(outcome, sendLetter: false, playSound: false);
        battlefield?.RemoveUnvisitedBattlefield();
        if (battlefield?.Map is { Disposed: false } map &&
            map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count > 0 &&
            (HasFallenDefender(map, scytherCorpse) || HasFallenDefender(map, lancerCorpse)))
        {
            SoulReturnOffers.TryOfferAfterLastStand(map);
        }
    }

    private static bool HasFallenDefender(Map map, Corpse corpse) =>
        corpse?.MapHeld == map && SoulReturnQuestPart.IsEligibleCorpse(corpse);

    private void EndUnavailable(string reason)
    {
        Log.Error($"[GD5ME] 背水一战 {quest.id} 中止：{reason}");
        if (realtime)
            debugOutcome = reason;
        Disable();
        LastStandSite battlefield = site;
        quest.End(QuestEndOutcome.Unknown);
        battlefield?.RemoveUnvisitedBattlefield();
    }

    public override void Cleanup()
    {
        base.Cleanup();
        ClearDefender(scyther, ScytherTag);
        ClearDefender(lancer, LancerTag);
        if (site is { Destroyed: false })
        {
            // 地图仍有玩家或黑衣机体时，交给地点的正常清理流程。
            site.FinishEncounter(scyther, lancer, realtime && !playerArrived);
            if (site.Spawned && !site.HasMap)
                site.Destroy();
        }
        // 历史任务不再持有结算后可能被游戏回收的机体和世界对象。
        scyther = lancer = null;
        site = null;
        Array.Clear(rosters);
        pendingWaves?.Clear();
        fallenRaiderIds = null;
    }

    private static void ClearDefender(Pawn pawn, string tag)
    {
        if (pawn == null)
            return;
        pawn.questTags?.Remove(tag);
        if (pawn.TryGetComp<CompBlackFaction>() is { } comp)
            comp.inMission = false;
        if (pawn is { Spawned: true, Dead: false } && pawn.Faction?.def == GDDefOf.BlackMechanoid)
            LastStandBattlefield.Retreat(pawn);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref site, "site");
        ExposeRealtimeData();
        Scribe_Values.Look(ref startedAt, "startedAt");
        Scribe_Values.Look(ref seed, "seed");
        Scribe_Values.Look(ref entered, "entered");
        Scribe_Values.Look(ref nextWave, "nextWave", 1);
        Scribe_Values.Look(ref withdrawing, "withdrawing");
        Scribe_References.Look(ref scyther, "scyther");
        Scribe_References.Look(ref lancer, "lancer");
        Scribe_Values.Look(ref scytherEscaped, "scytherEscaped");
        Scribe_Values.Look(ref lancerEscaped, "lancerEscaped");
        Scribe_Values.Look(ref timeoutSignal, "timeoutSignal");
        Scribe_Values.Look(ref bothSurvivedSignal, "bothSurvivedSignal");
        Scribe_Values.Look(ref oneSurvivedSignal, "oneSurvivedSignal");
        Scribe_Values.Look(ref allLostSignal, "allLostSignal");
        Scribe_Values.Look(ref hostileSignal, "hostileSignal");
        for (int i = 0; i < rosters.Length; i++)
            Scribe_Collections.Look(ref rosters[i], $"team{i}", LookMode.Def);
        Scribe_Collections.Look(ref waveRosterEnds, "waveRosterEnds", LookMode.Value);
        // 旧任务同样存有七队，但每波原为三、一、一、二队。沿用接取时的名单，避免读档后重复增援。
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            waveRosterEnds ??= [3, 4, 5, 7];
    }
}
