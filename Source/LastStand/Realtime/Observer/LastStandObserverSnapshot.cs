using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using xyzf.GD5ME.BlackMechShelter;

namespace xyzf.GD5ME.LastStand;

internal sealed class LastStandObserverSnapshot : IDisposable
{
    internal enum MarkerKind { Scyther, Lancer, Enemy, Boss, Other, Corpse }

    internal readonly record struct Marker(int Id, MarkerKind Kind, IntVec3 Position, bool Downed);

    internal readonly record struct FocusDetails(int Id, IntVec3 Position, IntVec3 Target, string SummaryLine, string TargetLine);

    private const float RefreshInterval = 0.20f;
    private const float GroundRefreshInterval = 0.60f;
    private static readonly Color32 GroundColor = new(44, 47, 50, 255);
    internal static readonly Color32 WallColor = new(147, 136, 121, 255);
    internal static readonly Color32 RockColor = new(98, 101, 106, 255);

    private readonly List<Marker> markers = new();
    private Color32[] groundPixels;
    private float nextRefresh, nextGroundRefresh;
    private int lastRefreshTick = -1;
    private int lastQuestCount = -1;
    private int lastWithdrawalTicks = -1;
    private bool lastHistorical;
    private bool groundDrawn;
    private LastStandQuestPart currentPart;
    private Map currentMap;
    private int? cachedFocusId;
    private int cachedFocusTick = -1;
    private FocusDetails? cachedFocusDetails;

    internal List<Marker> Markers => markers;
    internal Texture2D Ground { get; private set; }
    internal int MapId { get; private set; } = -1;
    internal IntVec3 MapSize { get; private set; }
    internal string Status { get; private set; }
    internal string Timing { get; private set; }
    internal string Withdrawal { get; private set; }
    internal int WithdrawalTicks { get; private set; } = -1;
    internal string WithdrawalProgressText { get; private set; }

    internal void Refresh()
    {
        float now = Time.realtimeSinceStartup;
        if (now < nextRefresh)
            return;
        nextRefresh = now + RefreshInterval;

        int tick = Find.TickManager.TicksGame;
        int questCount = Find.QuestManager.QuestsListForReading.Count;

        // 无活跃实时战场且历史任务数未变时跳过扫描，但允许新任务出现时自动接入。
        LastStandQuestPart part = FindPart(Find.QuestManager.ActiveQuestsListForReading, historical: false);
        bool historical = part == null;
        if (historical)
        {
            if (lastHistorical && questCount == lastQuestCount)
                return;
            part = FindPart(Find.QuestManager.QuestsListForReading, historical: true);
        }

        lastQuestCount = questCount;
        lastHistorical = historical;
        currentPart = part;

        Map map = historical ? null : part.BattleMap;
        Map validMap = map is { Disposed: false } ? map : null;
        currentMap = validMap;
        if (validMap == null)
            ReleaseMap();

        if (part == null)
        {
            WithdrawalTicks = -1;
            WithdrawalProgressText = null;
            Withdrawal = null;
            Timing = null;
            Status = "当前没有背水一战实时战场。";
            InvalidateFocus();
            return;
        }

        // 游戏暂停且地图与阶段未变时复用既有快照，避免空转重建与上传纹理。
        if (!historical && validMap != null && MapId == validMap.uniqueID && lastRefreshTick == tick && groundDrawn)
            return;

        lastRefreshTick = tick;
        InvalidateFocus();
        WithdrawalTicks = -1;
        Withdrawal = null;
        Timing = null;

        string wave = part.LastWave switch { < 0 => "尚未进场", 0 => "初始部署", _ => $"第 {part.LastWave} 波" };
        int elapsed = Mathf.Max(0, part.ElapsedTicks);
        Timing = $"已过 {elapsed / (float)GenDate.TicksPerHour:0.0} 游戏小时（{elapsed} 刻）　到场：{wave}";
        if (historical)
        {
            string result = part.ForcedExit ? "撤离超时兜底" : "任务已结束";
            Status = $"{result}　{part.DebugOutcome}";
            Withdrawal = $"飞螳：{ActualExit(part.ScytherEscaped)}　静螳：{ActualExit(part.LancerEscaped)}";
            WithdrawalProgressText = null;
            return;
        }

        if (validMap == null)
        {
            Status = "等待战场生成。";
            WithdrawalProgressText = null;
            return;
        }

        string arrival = part.PlayerArrived ? "玩家已到达" : "玩家未到达";
        Status = part.Withdrawing ? $"撤离中　{arrival}" : $"交战中　{arrival}";
        if (Ground == null || MapId != validMap.uniqueID || MapSize != validMap.Size)
        {
            ReleaseMap();
            currentMap = validMap;
            MapId = validMap.uniqueID;
            MapSize = validMap.Size;
            Ground = new Texture2D(MapSize.x, MapSize.z, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point
            };
            groundPixels = new Color32[MapSize.x * MapSize.z];
            groundDrawn = false;
            nextGroundRefresh = 0f;
        }

        // 后台阶段墙体不可破坏，只需首次绘制一次；玩家到场后才按周期刷新墙体变化。
        if (!groundDrawn || (part.PlayerArrived && now >= nextGroundRefresh))
        {
            RefreshGround(currentMap);
            groundDrawn = true;
            nextGroundRefresh = now + GroundRefreshInterval;
        }

        RefreshMarkers(currentMap, part, out int alive, out int downed);
        Timing += $"　敌方存活 {alive}（倒地 {downed}）";
        if (part.Withdrawing)
        {
            Withdrawal = $"飞螳：{DefenderState(part.Scyther, part.ScytherEscaped, currentMap)}　" +
                $"静螳：{DefenderState(part.Lancer, part.LancerEscaped, currentMap)}";
            if (!part.PlayerArrived)
            {
                WithdrawalTicks = Mathf.Clamp(part.RetreatElapsedTicks, 0, LastStandQuestPart.RetreatLimit);
                if (WithdrawalTicks != lastWithdrawalTicks || WithdrawalProgressText == null)
                {
                    lastWithdrawalTicks = WithdrawalTicks;
                    WithdrawalProgressText = $"{WithdrawalTicks} / {LastStandQuestPart.RetreatLimit} 刻";
                }
            }
            else
            {
                WithdrawalProgressText = null;
            }
        }
        else
        {
            WithdrawalProgressText = null;
        }
    }

    internal FocusDetails? ResolveFocus(Marker? focus)
    {
        if (focus is not { } marker || currentMap is not { Disposed: false } map || currentPart == null)
            return null;

        int tick = Find.TickManager.TicksGame;
        if (cachedFocusId == marker.Id && cachedFocusTick == tick && cachedFocusDetails is { } cached)
            return cached;

        cachedFocusId = marker.Id;
        cachedFocusTick = tick;

        if (marker.Kind == MarkerKind.Corpse)
        {
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse))
            {
                if (thing.thingIDNumber == marker.Id && thing is Corpse { Spawned: true } corpse)
                {
                    string summary = $"{corpse.LabelShort}（{corpse.Position.x}, {corpse.Position.z}）　行为：尸体";
                    cachedFocusDetails = new FocusDetails(marker.Id, corpse.Position, IntVec3.Invalid, summary, null);
                    return cachedFocusDetails;
                }
            }
            cachedFocusDetails = null;
            return null;
        }

        foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
        {
            if (pawn.thingIDNumber != marker.Id || pawn.Dead)
                continue;

            Job job = pawn.CurJob;
            LocalTargetInfo target = CurrentTarget(pawn, job, map);
            string behavior = BehaviorLabel(pawn, job,
                currentPart.Withdrawing && (marker.Kind is MarkerKind.Scyther or MarkerKind.Lancer), map);
            string summary = $"{pawn.LabelShort}（{pawn.Position.x}, {pawn.Position.z}）　行为：{behavior}";
            IntVec3 targetCell = target.IsValid ? target.Cell : IntVec3.Invalid;
            string targetLine = targetCell.IsValid
                ? $"目标：{target.Thing?.LabelShort ?? "地图位置"}（{targetCell.x}, {targetCell.z}）"
                : null;
            cachedFocusDetails = new FocusDetails(marker.Id, pawn.Position, targetCell, summary, targetLine);
            return cachedFocusDetails;
        }

        cachedFocusDetails = null;
        return null;
    }

    private void InvalidateFocus()
    {
        cachedFocusId = null;
        cachedFocusTick = -1;
        cachedFocusDetails = null;
    }

    private static LastStandQuestPart FindPart(List<Quest> quests, bool historical)
    {
        for (int i = quests.Count - 1; i >= 0; i--)
        {
            Quest quest = quests[i];
            if (quest.Historical != historical || quest.root?.root is not QuestNode_Root_LastStand)
                continue;

            foreach (QuestPart questPart in quest.PartsListForReading)
                if (questPart is LastStandQuestPart { Realtime: true } part &&
                    (!historical || !part.DebugOutcome.NullOrEmpty()))
                    return part;
        }
        return null;
    }

    private void RefreshGround(Map map)
    {
        Array.Fill(groundPixels, GroundColor);
        PaintWalls(map.listerBuildings.allBuildingsNonColonist, map);
        PaintWalls(map.listerBuildings.allBuildingsColonist, map);
        Ground.SetPixels32(groundPixels);
        Ground.Apply(updateMipmaps: false, makeNoLongerReadable: false);
    }

    private void PaintWalls(List<Building> buildings, Map map)
    {
        int width = MapSize.x;
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = buildings[i];
            if (!LastStandEnvironment.IsWall(building))
                continue;

            Color32 color = building.def.building?.isNaturalRock == true ? RockColor : WallColor;
            if (building.def.size == IntVec2.One)
            {
                IntVec3 pos = building.Position;
                if (pos.InBounds(map))
                    groundPixels[pos.z * width + pos.x] = color;
                continue;
            }

            CellRect footprint = building.OccupiedRect().ClipInsideMap(map);
            for (int z = footprint.minZ; z <= footprint.maxZ; z++)
                for (int x = footprint.minX; x <= footprint.maxX; x++)
                    groundPixels[z * width + x] = color;
        }
    }

    private void RefreshMarkers(Map map, LastStandQuestPart part, out int alive, out int downed)
    {
        alive = downed = 0;
        markers.Clear();
        List<Thing> corpses = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
        for (int i = 0; i < corpses.Count; i++)
        {
            if (corpses[i] is Corpse { Spawned: true } corpse)
                markers.Add(new Marker(corpse.thingIDNumber, MarkerKind.Corpse, corpse.Position, false));
        }

        Faction enemy = Faction.OfMechanoids;
        IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn.Dead)
                continue;

            bool isEnemy = enemy != null && pawn.Faction == enemy;
            if (isEnemy)
            {
                alive++;
                if (pawn.Downed)
                    downed++;
            }
            MarkerKind kind = pawn == part.Scyther ? MarkerKind.Scyther : pawn == part.Lancer ? MarkerKind.Lancer :
                !isEnemy ? MarkerKind.Other : LastStandForces.IsBoss(pawn.kindDef) ? MarkerKind.Boss : MarkerKind.Enemy;
            markers.Add(new Marker(pawn.thingIDNumber, kind, pawn.Position, pawn.Downed));
        }
    }

    private static LocalTargetInfo CurrentTarget(Pawn pawn, Job job, Map map)
    {
        if (pawn.stances?.curStance is Stance_Busy stance && TargetOnMap(stance.focusTarg, map))
            return stance.focusTarg;
        if (job != null)
        {
            // 黑衣机体接敌时，目标 A 是射击站位，目标 B 才是交战对象。
            if (job.def == ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk && TargetOnMap(job.targetB, map))
                return job.targetB;
            if (TargetOnMap(job.targetA, map))
                return job.targetA;
        }
        if (pawn.pather is { Moving: true } pather && TargetOnMap(pather.Destination, map))
            return pather.Destination;
        return LocalTargetInfo.Invalid;
    }

    private static bool TargetOnMap(LocalTargetInfo target, Map map) => target.IsValid &&
        (!target.HasThing || target.Thing.Spawned && target.Thing.Map == map) && target.Cell.InBounds(map);

    private static string BehaviorLabel(Pawn pawn, Job job, bool withdrawing, Map map)
    {
        if (pawn.Downed)
            return "倒地";
        if (withdrawing && RetreatActivity(job, map) is { } retreat)
            return retreat;
        if (job?.def is not { } def)
            return "待命";
        if (def == JobDefOf.AttackMelee)
            return "近战攻击";
        if (pawn.stances?.curStance is Stance_Warmup)
            return "瞄准";
        if (def == JobDefOf.AttackStatic || def == JobDefOf.UseVerbOnThing)
            return "远程攻击";
        if (def == JobDefOf.Wait_Combat)
            return "警戒";
        if (def == ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk)
            return job.targetB.HasThing ? "寻找射击位置" : "移动";
        if (def == JobDefOf.Goto)
            return "移动";
        if (def == ShelterBehaviorDefOf.GD5ME_BlackMechShelterWait)
            return "待命";
        return def.defName;
    }

    private static string DefenderState(Pawn pawn, bool escaped, Map map)
    {
        if (escaped)
            return "已实际撤出";
        if (pawn is { Dead: true })
            return "已阵亡";
        if (pawn is not { Spawned: true } || pawn.Map != map)
            return "未确认离图";
        if (pawn.Downed)
            return "倒地";
        return RetreatActivity(pawn.CurJob, map) ?? "等待撤离路线";
    }

    private static string RetreatActivity(Job job, Map map)
    {
        if (job == null)
            return null;
        if (job.exitMapOnArrival || job.def == JobDefOf.ExitMapFlying)
            return "向地图边缘撤离";
        if ((job.def == JobDefOf.Mine || job.def == JobDefOf.AttackMelee || job.def == JobDefOf.UseVerbOnThing) &&
            job.targetA.Thing is Building { Spawned: true } obstacle && obstacle.Map == map)
            return "清理障碍";
        return null;
    }

    private static string ActualExit(bool escaped) => escaped ? "已实际撤出" : "未实际撤出";

    private void ReleaseMap()
    {
        markers.Clear();
        MapId = -1;
        MapSize = default;
        groundDrawn = false;
        currentMap = null;
        InvalidateFocus();
        if (Ground != null)
            UnityEngine.Object.Destroy(Ground);
        Ground = null;
        groundPixels = null;
    }

    public void Dispose()
    {
        currentPart = null;
        ReleaseMap();
    }
}
