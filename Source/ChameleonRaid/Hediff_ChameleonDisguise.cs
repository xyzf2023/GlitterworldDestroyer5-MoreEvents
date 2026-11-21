using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class Hediff_ChameleonDisguise : Hediff
{
    private const int RevealDistance = 20;
    private static readonly ConditionalWeakTable<Pawn, Hediff_ChameleonDisguise> ActiveDisguises = new();
    // 以实际追加的魔君为索引。即使它先显形，仍能清除同批成员，包括已离开地图的成员。
    private static readonly ConditionalWeakTable<Pawn, ConditionalWeakTable<Pawn, Hediff_ChameleonDisguise>> RaidMembers = new();

    private PawnKindDef disguiseKind;
    private ThingDef weapon;
    private ThingDef weaponStuff;
    private WeakReference<Pawn> sourceChameleon;
    private bool raidLeader;
    private IntVec3 lastCheckedCell = IntVec3.Invalid;

    internal PawnKindDef DisguiseKind => disguiseKind;
    internal ThingDef Weapon => weapon;
    internal ThingDef WeaponStuff => weaponStuff;
    internal bool IsRaidDisguise => def == ChameleonRaidDefOf.GD5ME_RaidDisguise;
    public override bool Visible => IsRaidDisguise && disguiseKind != null;
    public override bool ShouldRemove => disguiseKind == null || base.ShouldRemove || SourceUnavailable;

    private bool SourceUnavailable => IsRaidDisguise && !raidLeader
        && sourceChameleon?.Target is not { Dead: false, Destroyed: false };

    internal static bool Available => ChameleonRaidDefOf.Mech_Chameleon != null
        && ChameleonRaidDefOf.GD5ME_ChameleonDisguise != null
        && ChameleonRaidDefOf.GD5ME_ChameleonDisguiseBlacklist != null;

    // 原版开始生成袭击前确认至少有可用外观，编队尚未确定时不抽取机型。
    internal static PawnKindDef FindAvailableKind() => DefDatabase<PawnKindDef>.AllDefsListForReading
        .FirstOrDefault(kind => IsDisguiseCandidate(kind) && ChameleonDisguiseVisuals.CanResolve(kind));

    private static bool IsAllowedAppearance(PawnKindDef kind) => kind?.race?.race?.IsMechanoid == true
        && !ChameleonRaidDefOf.GD5ME_ChameleonDisguiseBlacklist.pawnKindDefNames.Contains(kind.defName);

    private static bool IsDisguiseCandidate(PawnKindDef kind) => IsAllowedAppearance(kind)
        && kind.race != ChameleonRaidDefOf.Mech_Chameleon.race && ChameleonDisguiseVisuals.CanDisplay(kind);

    internal static List<PawnKindDef> GetRaidAppearances() => DefDatabase<PawnKindDef>.AllDefsListForReading
        .Where(kind => IsAllowedAppearance(kind) && ChameleonDisguiseVisuals.CanResolve(kind)).ToList();

    internal static void ApplyToRaid(Pawn boss, List<Pawn> ordinary, List<PawnKindDef> appearances)
    {
        foreach (Pawn pawn in ordinary)
        {
            if (pawn.RaceProps.IsMechanoid)
                ApplyTo(pawn, appearances.RandomElement(), boss);
        }

        ApplyTo(boss, appearances.RandomElement(), boss);
    }

    internal static void ApplyFromRaid(Pawn boss, List<Pawn> ordinary, PawnKindDef fallbackKind)
    {
        // 从真实队员中抽取，常见机型自然更常被模仿，并保留该队员实际分配到的主武器。
        List<Pawn> candidates = ordinary.Where(p => IsDisguiseCandidate(p?.kindDef)).ToList();
        candidates.Shuffle();
        Pawn sample = candidates.Find(p => ChameleonDisguiseVisuals.CanResolve(p.kindDef));
        if (sample == null)
        {
            List<PawnKindDef> otherKinds = DefDatabase<PawnKindDef>.AllDefsListForReading.Where(IsDisguiseCandidate).ToList();
            otherKinds.Shuffle();
            ApplyTo(boss, otherKinds.Find(ChameleonDisguiseVisuals.CanResolve) ?? fallbackKind);
            return;
        }

        Thing primary = sample.equipment?.Primary;
        ApplyAppearance(boss, sample.kindDef, primary?.def, primary?.Stuff);
    }

    private static void ApplyTo(Pawn pawn, PawnKindDef disguiseKind, Pawn raidSource = null)
    {
        ThingDef primary = ChameleonDisguiseWeapons.ChooseFor(disguiseKind, out ThingDef stuff);
        ApplyAppearance(pawn, disguiseKind, primary, stuff, raidSource);
    }

    private static void ApplyAppearance(Pawn pawn, PawnKindDef kind, ThingDef primary, ThingDef stuff, Pawn raidSource = null)
    {
        HediffDef disguiseDef = raidSource == null
            ? ChameleonRaidDefOf.GD5ME_ChameleonDisguise : ChameleonRaidDefOf.GD5ME_RaidDisguise;
        var disguise = (Hediff_ChameleonDisguise)HediffMaker.MakeHediff(disguiseDef, pawn);
        disguise.disguiseKind = kind;
        disguise.weapon = primary;
        disguise.weaponStuff = stuff;
        disguise.raidLeader = pawn == raidSource;
        if (raidSource != null && !disguise.raidLeader)
            disguise.sourceChameleon = new WeakReference<Pawn>(raidSource);

        pawn.health.AddHediff(disguise);
        ChameleonDisguiseVisuals.Refresh(pawn);
    }

    internal static Hediff_ChameleonDisguise For(Pawn pawn)
    {
        // 只有已登记的角色读取健康列表。原版直接清空健康列表时不会调用移除回调。
        return pawn != null && ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise disguise)
            && disguise.disguiseKind != null && pawn.health.hediffSet.hediffs.Contains(disguise) ? disguise : null;
    }

    internal static PawnKindDef KindFor(Pawn pawn) => For(pawn)?.disguiseKind;

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        Track();
    }

    private void Track()
    {
        if (disguiseKind == null)
            return;

        ActiveDisguises.AddOrUpdate(pawn, this);
        if (sourceChameleon?.Target is Pawn source)
            RaidMembers.GetOrCreateValue(source).AddOrUpdate(pawn, this);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref disguiseKind, "disguiseKind");
        Scribe_Defs.Look(ref weapon, "disguiseWeapon");
        Scribe_Defs.Look(ref weaponStuff, "disguiseWeaponStuff");
        if (IsRaidDisguise)
        {
            Scribe_References.Look(ref sourceChameleon, "sourceChameleon");
            Scribe_Values.Look(ref raidLeader, "raidLeader");
        }

        // 此时已解析来源关系。已被世界清理的来源无法恢复，剩余状态在健康更新时清除。
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (SourceUnavailable)
                disguiseKind = null;
            else
                Track();
        }
    }

    public override void PostTick()
    {
        // 移动时逐格判定；停在原地时也能识别刚建成的炮塔和新分配的床位。
        if ((IsRaidDisguise && !raidLeader) || !pawn.Spawned
            || (pawn.Position == lastCheckedCell && !pawn.IsHashIntervalTick(30)))
            return;

        lastCheckedCell = pawn.Position;
        Map map = pawn.Map;
        foreach (Building building in map.listerBuildings.allBuildingsColonistCombatTargets)
        {
            if (building is Building_Turret && InRange(building))
            {
                Reveal(map, pawn.Position);
                return;
            }
        }
        foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Bed))
        {
            if (thing is Building_Bed bed && bed.Faction == Faction.OfPlayer && InRange(bed)
                && bed.OwnersForReading.Exists(owner => owner.IsColonist))
            {
                Reveal(map, pawn.Position);
                return;
            }
        }
    }

    private bool InRange(Building building)
    {
        IntVec3 closestCell = building.OccupiedRect().ClosestCellTo(pawn.Position);
        return pawn.Position.DistanceToSquared(closestCell) <= RevealDistance * RevealDistance;
    }

    internal void Reveal(Map map, IntVec3 hitCell)
    {
        // 嵌套伤害可能多次回到同一状态，先消费伪装再执行刷新和通知。
        if (For(pawn) != this)
            return;

        string disguiseLabel = disguiseKind.label;
        disguiseKind = null;
        pawn.health.RemoveHediff(this);
        if (IsRaidDisguise && !raidLeader)
            return;

        Thing target = pawn.Dead ? pawn.Corpse : pawn;
        LookTargets targets = target?.Spawned == true ? new LookTargets(target)
            : map != null ? new LookTargets(hitCell, map) : LookTargets.Invalid;
        IncidentDef incident = ChameleonRaidDefOf.GD5ME_ChameleonRaid;
        Find.LetterStack.ReceiveLetter(incident.letterLabel, incident.letterText.Formatted(disguiseLabel.Named("DISGUISE")),
            LetterDefOf.ThreatBig, targets);
    }

    internal static void RevealRaidMembers(Pawn source)
    {
        if (!RaidMembers.TryGetValue(source, out var members))
            return;

        RaidMembers.Remove(source);
        foreach (var entry in members)
            entry.Value.Reveal(null, IntVec3.Invalid);
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        if (ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise active) && active == this)
            ActiveDisguises.Remove(pawn);
        if (sourceChameleon?.Target is Pawn source && RaidMembers.TryGetValue(source, out var members)
            && members.TryGetValue(pawn, out Hediff_ChameleonDisguise member) && member == this)
            members.Remove(pawn);

        ChameleonDisguiseVisuals.Refresh(pawn);
    }
}
