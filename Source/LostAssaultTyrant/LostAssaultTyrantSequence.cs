using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

public sealed class LostAssaultTyrantSequence : Thing
{
    private enum VisitPhase { Approaching, AtRoom, Leaving }

    private const float TravelCellsPerTick = 8f / 60f;
    private const int ApproachLetterLeadTicks = 120;
    // 南向贴图高 512 像素，示意图的地面线距顶约 351 像素。
    private const float PeekFraction = 0.685f;
    private const float LookAngle = 15f;
    private const int ArrivalWaitTicks = 120;
    private const int RiseTicks = 36;
    private const int LeftTurnStart = RiseTicks + 60;
    private const int LeftHoldStart = LeftTurnStart + 30;
    private const int RightTurnStart = LeftHoldStart + 30;
    private const int RightHoldStart = RightTurnStart + 60;
    private const int ReturnTurnStart = RightHoldStart + 30;
    private const int CenterHoldStart = ReturnTurnStart + 30;
    private const int BubbleStart = CenterHoldStart + 120;
    private const int BubbleEnd = BubbleStart + 120;
    private const int SubmergeStart = BubbleEnd + 45;
    private const int DepartureTick = SubmergeStart + RiseTicks;
    private const int DepartureLetterDelay = 120;

    private IntVec3 origin = IntVec3.Invalid;
    private IntVec3 destination = IntVec3.Invalid;
    private VisitPhase phase;
    private int elapsedTicks;
    private ChoiceLetter openingLetter;

    private int approachLetterTick;
    private Vector3 ground;
    private LostAssaultTyrantVisuals visuals;

    public override Vector3 DrawPos => ground;
    // 读档生成可能位于加载线程；贴图、材质和网格在首次主线程更新或绘制时取得。
    private LostAssaultTyrantVisuals Visuals => visuals ??= new LostAssaultTyrantVisuals();

    internal void Initialize(IntVec3 start, IntVec3 destination)
    {
        origin = start;
        this.destination = destination;
    }

    internal void BeginTravel(ChoiceLetter letter)
    {
        openingLetter = letter;
        StartTrail();
    }

    private void StartTrail()
    {
        Visuals.TickTravel(this, ground, 0);
        LeaveRubble();
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        // 原版通用“生成物品”也会列出无形物体；只有事件选好了首尾坐标才可开始。
        if (!origin.InBounds(map) || !destination.InBounds(map))
        {
            Destroy();
            return;
        }

        if (phase == VisitPhase.Approaching)
        {
            // 短路线在最后三分之一程提醒，长路线在抵达前 120 刻提醒。
            int travelTicks = Mathf.CeilToInt(origin.DistanceTo(destination) / TravelCellsPerTick);
            approachLetterTick = travelTicks - Mathf.Min(ApproachLetterLeadTicks, travelTicks / 3);
        }

        ground = phase == VisitPhase.AtRoom ? destination.ToVector3Shifted() : TravelPosition();
        base.SpawnSetup(map, respawningAfterLoad);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref origin, "origin", IntVec3.Invalid);
        Scribe_Values.Look(ref destination, "destination", IntVec3.Invalid);
        Scribe_Values.Look(ref phase, "phase", VisitPhase.Approaching);
        Scribe_Values.Look(ref elapsedTicks, "elapsedTicks");
        if (Scribe.mode == LoadSaveMode.Saving && openingLetter != null && !Find.Archive.Contains(openingLetter))
            openingLetter = null;
        Scribe_References.Look(ref openingLetter, "openingLetter");
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        elapsedTicks++;
        if (phase != VisitPhase.AtRoom)
        {
            TickTravel();
            return;
        }

        if (elapsedTicks >= DepartureTick)
        {
            // 完全潜回地下时只选一次出口，存档保留本段首尾和已行进的刻数。
            origin = destination;
            destination = LostAssaultTyrantSite.RandomEdgeCell(Map);
            phase = VisitPhase.Leaving;
            elapsedTicks = 0;
            StartTrail();
            QueueDepartureLetter();
        }
        else if (elapsedTicks < RiseTicks)
            Visuals.TickDig(Map, ground, elapsedTicks + ArrivalWaitTicks);
        else if (elapsedTicks >= SubmergeStart)
            Visuals.TickDig(Map, ground, elapsedTicks - SubmergeStart);
    }

    private Vector3 TravelPosition() =>
        Vector3.MoveTowards(origin.ToVector3Shifted(), destination.ToVector3Shifted(), elapsedTicks * TravelCellsPerTick);

    private void TickTravel()
    {
        ground = TravelPosition();
        IntVec3 next = ground.ToIntVec3();
        if (next != Position)
        {
            Position = next;
            LeaveRubble();
        }

        if (ground != destination.ToVector3Shifted())
        {
            if (phase == VisitPhase.Approaching && elapsedTicks == approachLetterTick)
                SendApproachLetter();
            Visuals.TickTravel(this, ground, elapsedTicks);
            return;
        }

        if (phase == VisitPhase.Leaving)
        {
            Destroy();
            return;
        }

        phase = VisitPhase.AtRoom;
        // 房间内以开始出土为第 0 刻；负数期间只在目标点扬尘，读档后继续倒计时。
        elapsedTicks = -ArrivalWaitTicks;
        visuals?.EndTravelSound();
        FixOpeningLetterTarget();
        Visuals.TickDig(Map, ground, 0);
    }

    private void LeaveRubble()
    {
        // 已有碎石保留原厚度，不能落污物的格子也不向相邻房间扩散。
        if (Position.GetFirstThing(Map, ThingDefOf.Filth_RubbleRock) == null)
            FilthMaker.TryMakeFilth(Position, Map, ThingDefOf.Filth_RubbleRock, shouldPropagate: false);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        if (phase != VisitPhase.AtRoom || elapsedTicks <= 0)
            return;

        int riseTicks = Mathf.Min(Mathf.Min(elapsedTicks, DepartureTick - elapsedTicks), RiseTicks);
        float visibleFraction = PeekFraction * riseTicks / RiseTicks;
        Visuals.Draw(drawLoc, visibleFraction, LookAngleAtTick(elapsedTicks), elapsedTicks >= BubbleStart && elapsedTicks < BubbleEnd);
    }

    private static float LookAngleAtTick(int tick)
    {
        if (tick <= LeftTurnStart || tick >= CenterHoldStart)
            return 0f;

        // 每段转动缓入缓出；到达侧面的目标角度后，插值保持在终点，直到下段转动开始。
        if (tick < RightTurnStart)
            return Mathf.SmoothStep(0f, -LookAngle, Mathf.InverseLerp(LeftTurnStart, LeftHoldStart, tick));
        if (tick < ReturnTurnStart)
            return Mathf.SmoothStep(-LookAngle, LookAngle, Mathf.InverseLerp(RightTurnStart, RightHoldStart, tick));
        return Mathf.SmoothStep(LookAngle, 0f, Mathf.InverseLerp(ReturnTurnStart, CenterHoldStart, tick));
    }

    private void FixOpeningLetterTarget()
    {
        if (openingLetter == null)
            return;

        openingLetter.lookTargets = new LookTargets(destination, Map);
        openingLetter = null;
    }

    private void SendApproachLetter()
    {
        LostAssaultTyrantLetterSettings settings = LostAssaultTyrantLetterSettings.Get();
        Find.LetterStack.ReceiveLetter(settings.approachLetterLabel, settings.approachLetterText,
            LetterDefOf.ThreatBig, new LookTargets(destination, Map));
    }

    private void QueueDepartureLetter()
    {
        // 由原版信件队列保存投递时间，短路线提前离图也会按时送达。
        LostAssaultTyrantLetterSettings settings = LostAssaultTyrantLetterSettings.Get();
        Find.LetterStack.ReceiveLetter(settings.departureLetterLabel, settings.departureLetterText,
            LetterDefOf.NeutralEvent, new LookTargets(destination, Map), delayTicks: DepartureLetterDelay);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        FixOpeningLetterTarget();
        visuals?.Cleanup();
        base.DeSpawn(mode);
    }

    public override void Notify_MyMapRemoved()
    {
        if (openingLetter != null)
            openingLetter.lookTargets = LookTargets.Invalid;
        visuals?.Cleanup();
        base.Notify_MyMapRemoved();
    }
}
