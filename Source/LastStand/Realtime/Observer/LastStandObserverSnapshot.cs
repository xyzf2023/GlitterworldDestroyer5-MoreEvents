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

    internal readonly record struct Marker(int Id, MarkerKind Kind, IntVec3 Position, bool Downed,
        string Label, string Behavior, IntVec3 Target, string TargetLabel);

    private const float RefreshInterval = 0.20f;
    private const float GroundRefreshInterval = 0.60f;
    private static readonly Color32 GroundColor = new(44, 47, 50, 255);
    internal static readonly Color32 WallColor = new(147, 136, 121, 255);
    internal static readonly Color32 RockColor = new(98, 101, 106, 255);

    private readonly List<Marker> markers = new();
    private Color32[] groundPixels;
    private float nextRefresh, nextGroundRefresh;

    internal IReadOnlyList<Marker> Markers => markers;
    internal Texture2D Ground { get; private set; }
    internal int MapId { get; private set; } = -1;
    internal IntVec3 MapSize { get; private set; }
    internal string Status { get; private set; }
    internal string Timing { get; private set; }
    internal string Withdrawal { get; private set; }
    internal int WithdrawalTicks { get; private set; } = -1;

    internal void Refresh()
    {
        float now = Time.realtimeSinceStartup;
        if (now < nextRefresh)
            return;
        nextRefresh = now + RefreshInterval;

        // 每次只读取当时的地图和机体，窗口缓存不持有会被游戏回收的引用。
        LastStandQuestPart part = FindPart(Find.QuestManager.ActiveQuestsListForReading, historical: false);
        bool historical = part == null;
        part ??= FindPart(Find.QuestManager.QuestsListForReading, historical: true);
        Map map = historical ? null : part.BattleMap;
        if (map is not { Disposed: false })
            ReleaseMap();

        WithdrawalTicks = -1;
        Withdrawal = null;
        Timing = null;
        if (part == null)
        {
            Status = "当前没有背水一战实时战场。";
            return;
        }

        string wave = part.LastWave switch { < 0 => "尚未进场", 0 => "初始部署", _ => $"第 {part.LastWave} 波" };
        int elapsed = Mathf.Max(0, part.ElapsedTicks);
        Timing = $"已过 {elapsed / (float)GenDate.TicksPerHour:0.0} 游戏小时（{elapsed} 刻）　到场：{wave}";
        if (historical)
        {
            string result = part.ForcedExit ? "撤离超时兜底" : "任务已结束";
            Status = $"{result}　{part.DebugOutcome}";
            Withdrawal = $"飞螳：{ActualExit(part.ScytherEscaped)}　静螳：{ActualExit(part.LancerEscaped)}";
            // 此次观察已结束。关闭再打开可选择新的任务，无需继续扫描历史列表。
            nextRefresh = float.PositiveInfinity;
            return;
        }

        if (map is not { Disposed: false })
        {
            Status = "等待战场生成。";
            return;
        }

        string arrival = part.PlayerArrived ? "玩家已到达" : "玩家未到达";
        Status = part.Withdrawing ? $"撤离中　{arrival}" : $"交战中　{arrival}";
        if (Ground == null || MapId != map.uniqueID || MapSize != map.Size)
        {
            ReleaseMap();
            MapId = map.uniqueID;
            MapSize = map.Size;
            Ground = new Texture2D(MapSize.x, MapSize.z, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point
            };
            groundPixels = new Color32[MapSize.x * MapSize.z];
            nextGroundRefresh = 0f;
        }
        if (now >= nextGroundRefresh)
        {
            RefreshGround(map);
            nextGroundRefresh = now + GroundRefreshInterval;
        }

        RefreshMarkers(map, part, out int alive, out int downed);
        Timing += $"　敌方存活 {alive}（倒地 {downed}）";
        if (part.Withdrawing)
        {
            Withdrawal = $"飞螳：{DefenderState(part.Scyther, part.ScytherEscaped, map)}　" +
                $"静螳：{DefenderState(part.Lancer, part.LancerEscaped, map)}";
            if (!part.PlayerArrived)
                WithdrawalTicks = Mathf.Clamp(part.RetreatElapsedTicks, 0, LastStandQuestPart.RetreatLimit);
        }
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
        foreach (Building building in buildings)
        {
            if (!LastStandEnvironment.IsWall(building))
                continue;

            CellRect footprint = building.OccupiedRect().ClipInsideMap(map);
            Color32 color = building.def.building?.isNaturalRock == true ? RockColor : WallColor;
            for (int z = footprint.minZ; z <= footprint.maxZ; z++)
                for (int x = footprint.minX; x <= footprint.maxX; x++)
                    groundPixels[z * MapSize.x + x] = color;
        }
    }

    private void RefreshMarkers(Map map, LastStandQuestPart part, out int alive, out int downed)
    {
        alive = downed = 0;
        markers.Clear();
        foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse))
            if (thing is Corpse { Spawned: true } corpse)
                markers.Add(new Marker(corpse.thingIDNumber, MarkerKind.Corpse, corpse.Position, false,
                    corpse.LabelShort, "尸体", IntVec3.Invalid, null));

        Faction enemy = Faction.OfMechanoids;
        foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
        {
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
            Job job = pawn.CurJob;
            LocalTargetInfo target = CurrentTarget(pawn, job, map);
            string behavior = BehaviorLabel(pawn, job,
                part.Withdrawing && (kind is MarkerKind.Scyther or MarkerKind.Lancer), map);
            markers.Add(new Marker(pawn.thingIDNumber, kind, pawn.Position, pawn.Downed, pawn.LabelShort,
                behavior, target.IsValid ? target.Cell : IntVec3.Invalid, target.Thing?.LabelShort));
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
        if (Ground != null)
            UnityEngine.Object.Destroy(Ground);
        Ground = null;
        groundPixels = null;
    }

    public void Dispose() => ReleaseMap();
}
