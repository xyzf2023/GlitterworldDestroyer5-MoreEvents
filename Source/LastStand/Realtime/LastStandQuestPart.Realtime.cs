using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.LastStand;

public sealed partial class LastStandQuestPart
{
    internal const int RetreatLimit = 1800;
    internal bool realtime;
    private bool playerArrived, forcedExit;
    private bool scytherForcedExit, lancerForcedExit;
    private int retreatStartedAt = -1;
    private string debugOutcome;
    private List<LastStandWaveDeployment> pendingWaves = new();
    private HashSet<int> fallenRaiderIds;

    internal bool Realtime => realtime;
    internal bool PlayerArrived => realtime ? playerArrived : entered;
    internal Map BattleMap => site?.Map;
    internal Pawn Scyther => scyther;
    internal Pawn Lancer => lancer;
    private int ObserverTick => quest.cleanupTick >= 0 && quest.Historical ? quest.cleanupTick : Find.TickManager.TicksGame;
    internal int ElapsedTicks => ObserverTick - startedAt;
    internal int LastWave => entered ? nextWave - 1 : -1;
    internal bool Withdrawing => withdrawing;
    internal int RetreatElapsedTicks => retreatStartedAt < 0 ? 0 : ObserverTick - retreatStartedAt;
    internal bool ScytherEscaped => scytherEscaped && !scytherForcedExit;
    internal bool LancerEscaped => lancerEscaped && !lancerForcedExit;
    internal bool ForcedExit => forcedExit;
    internal string DebugOutcome => debugOutcome;
    internal string BeforeArrivalLostSignal => $"Quest{quest.id}.BeforeArrivalLost";
    internal string SelfRetreatBothSignal => $"Quest{quest.id}.SelfRetreatBoth";
    internal string SelfRetreatScytherSignal => $"Quest{quest.id}.SelfRetreatScyther";
    internal string SelfRetreatLancerSignal => $"Quest{quest.id}.SelfRetreatLancer";

    private bool StartRealtime(Map map)
    {
        if (entered)
            return true;
        LastStandEnvironment.Begin(map);
        if (!LastStandBattlefield.StartRealtime(map, seed, out scyther, out lancer))
        {
            LastStandEnvironment.End(map);
            return false;
        }
        QuestUtility.AddQuestTag(ref scyther.questTags, ScytherTag);
        QuestUtility.AddQuestTag(ref lancer.questTags, LancerTag);
        if (!LastStandWaveDeployment.TryCreate(map, seed, 0, TeamsForWave(0), scyther, lancer,
                pendingWaves, out var opening) || !opening.TryAdvance(map, scyther, lancer))
        {
            // 第 0 波初始化半途失败时回滚已生成的守军并恢复环境，避免残留半成品战场。
            if (scyther is { Destroyed: false })
                scyther.Destroy();
            if (lancer is { Destroyed: false })
                lancer.Destroy();
            scyther = lancer = null;
            LastStandEnvironment.End(map);
            return false;
        }
        if (!opening.Complete)
            pendingWaves.Add(opening);
        entered = true;
        nextWave = 1;
        return true;
    }

    // 由实际到访流程在目的地地图就绪时调用，后台建图、读档和观察窗均不使用此入口。
    internal void PlayerEntered(Map map, bool pause = true)
    {
        if (!realtime || playerArrived || quest.Historical || State != QuestPartState.Enabled || map != site?.Map)
            return;
        // 同一游戏刻内援军也可能先于首次任务刻到达。
        if (!StartRealtime(map))
        {
            EndUnavailable("实时战场初始布置失败。");
            return;
        }
        playerArrived = true;
        site.ResumeBattlefield(map);
        if (pause)
            Find.TickManager.Pause();
        // 原版在任务刻之前更新世界到访；同刻稍早完成的阵亡或离图仍按抵达前结局处理。
        CheckSurvivors(resolvedBeforeArrival: true);
    }

    private void TickRealtime(int elapsed)
    {
        try
        {
            Map map = site.Map;
            if (!entered)
            {
                map ??= GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.PreferredMapSize, null);
                if (map == null || !StartRealtime(map))
                {
                    EndUnavailable("实时战场初始布置失败。");
                    return;
                }
            }
            if (map == null || map.Disposed)
            {
                EndUnavailable("实时战场已被移除。");
                return;
            }
            if (CheckSurvivors())
                return;

            while (nextWave <= LastStandForces.FinalWave && elapsed >= NextWaveElapsedTicks)
            {
                int wave = nextWave;
                if (!LastStandWaveDeployment.TryCreate(map, seed, wave, TeamsForWave(wave), scyther, lancer,
                        pendingWaves, out var deployment))
                {
                    EndUnavailable($"第 {wave} 波未找到可达边缘。");
                    return;
                }
                pendingWaves.Add(deployment);
                nextWave++;
            }
            for (int i = 0; i < pendingWaves.Count;)
            {
                LastStandWaveDeployment wave = pendingWaves[i];
                bool notifyOnArrival = playerArrived && wave.Wave > 0 && !wave.HasArrived;
                if (!wave.TryAdvance(map, scyther, lancer))
                {
                    EndUnavailable("一支机械巢编队未能完成边缘部署。");
                    return;
                }
                // 入口暂时封闭时，等这一波首批机体真正进场再通知玩家。
                if (notifyOnArrival && wave.HasArrived)
                    Find.SignalManager.SendSignal(new Signal(wave.Wave == LastStandForces.FinalWave ?
                        FinalRaidArrivedSignal : RaidArrivedSignal, wave.LookTargets(map).Named("SUBJECT")));
                if (wave.Complete)
                    pendingWaves.RemoveAt(i);
                else
                    i++;
            }

            if (!withdrawing && elapsed >= Deadline && pendingWaves.Count == 0 &&
                (elapsed - Deadline) % 30 == 0 && !HasAssaultThreat(map))
            {
                withdrawing = true;
                retreatStartedAt = Find.TickManager.TicksGame;
                if (!BeginRetreat(scyther, map) || !BeginRetreat(lancer, map))
                {
                    EndUnavailable("幸存机体未能开始撤离。");
                    return;
                }
            }
            if (withdrawing && !playerArrived && !forcedExit && RetreatElapsedTicks >= RetreatLimit)
            {
                forcedExit = true;
                scytherForcedExit = !scytherEscaped && StillHere(scyther, map);
                lancerForcedExit = !lancerEscaped && StillHere(lancer, map);
                // 普通保底会随地图回收送走守军。飞船占用地图时先让已保底的机体离图。
                if (LastStandPlayerArrival.IsGravshipLandingMap(map))
                {
                    if (scytherForcedExit && scyther.Spawned)
                        scyther.ExitMap(allowedToJoinOrCreateCaravan: false, Rot4.Invalid);
                    if (lancerForcedExit && lancer.Spawned)
                        lancer.ExitMap(allowedToJoinOrCreateCaravan: false, Rot4.Invalid);
                }
                scytherEscaped |= scytherForcedExit;
                lancerEscaped |= lancerForcedExit;
                CheckSurvivors();
            }
        }
        catch (Exception ex)
        {
            if (quest.Historical)
                throw;
            EndUnavailable($"实时交战中止：{ex}");
        }
    }

    private static bool warUrchinResolved;
    private static PawnKindDef warUrchinKind;

    internal void RecordFallenRaider(Pawn pawn) => (fallenRaiderIds ??= new()).Add(pawn.thingIDNumber);

    private bool HasAssaultThreat(Map map)
    {
        if (!warUrchinResolved)
        {
            warUrchinKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_WarUrchin");
            warUrchinResolved = true;
        }

        Faction black = GDUtility.BlackMechanoid;
        foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfMechanoids))
        {
            // 原版复活会保留机体编号，但会给敌机重新分配常规袭击队。
            if (!pawn.Downed && (fallenRaiderIds?.Contains(pawn.thingIDNumber) == true ||
                pawn.GetLord()?.LordJob is LordJob_LastStandAssault ||
                (warUrchinKind != null && pawn.kindDef == warUrchinKind)) &&
                GenHostility.IsActiveThreatTo(pawn, black, canBeFogged: true))
                return true;
        }
        return false;
    }

    private void RecordOutcome(string signal)
    {
        if (signal == hostileSignal)
        {
            debugOutcome = "黑衣派系已敌对";
            return;
        }
        string blade = scytherEscaped ? "已撤离" : "阵亡";
        string gun = lancerEscaped ? "已撤离" : "阵亡";
        debugOutcome = $"飞螳{blade}，静螳{gun}";
        if (forcedExit)
            debugOutcome += "（后台撤离保底）";
    }

    private void ExposeRealtimeData()
    {
        Scribe_Values.Look(ref realtime, "realtime");
        if (!realtime)
            return;
        Scribe_Values.Look(ref playerArrived, "playerArrived");
        Scribe_Values.Look(ref forcedExit, "forcedExit");
        Scribe_Values.Look(ref scytherForcedExit, "scytherForcedExit");
        Scribe_Values.Look(ref lancerForcedExit, "lancerForcedExit");
        Scribe_Values.Look(ref retreatStartedAt, "retreatStartedAt", -1);
        Scribe_Values.Look(ref debugOutcome, "realtimeOutcome");
        Scribe_Collections.Look(ref pendingWaves, "pendingWaves", LookMode.Deep);
        Scribe_Collections.Look(ref fallenRaiderIds, "fallenRaiderIds", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            pendingWaves ??= new();
    }
}
