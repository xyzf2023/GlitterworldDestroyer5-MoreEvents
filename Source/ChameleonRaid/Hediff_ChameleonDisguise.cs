using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class Hediff_ChameleonDisguise : Hediff
{
    private const int RevealDistance = 20;
    private static readonly Dictionary<Pawn, Hediff_ChameleonDisguise> ActiveDisguises = new();
    // 以实际追加的魔君为索引。即使它先显形，仍能清除同批成员，包括已离开地图的成员。
    private static readonly Dictionary<Pawn, HashSet<Hediff_ChameleonDisguise>> RaidMembers = new();
    private static Game trackedGame;

    private static HashSet<string> cachedBlacklist;
    private static PawnKindDef[] cachedAllowedAppearances;
    private static PawnKindDef[] cachedDisguiseCandidates;

    private PawnKindDef disguiseKind;
    private ThingDef weapon;
    private ThingDef weaponStuff;
    private Verse.WeakReference<Pawn> sourceChameleon;
    private bool raidLeader;
    private IntVec3 lastCheckedCell = IntVec3.Invalid;

    // 非序列化运行时缓存，直接挂在伪装实例上，消除每帧弱表查找与重复计算。
    private Pawn cachedSourceChameleon;
    internal ChameleonDisguiseVisuals.Appearance CachedAppearance;
    internal bool AppearanceResolved;
    internal ThingWithComps CachedDrawWeapon;
    internal bool MeleeAppearanceResolved;
    internal bool CachedIsMeleeAppearance;
    internal bool WeaponDrawMetricsResolved;
    internal ModExtension_WeaponDrawOffset CachedWeaponDrawOffset;
    internal float CachedWeaponDistanceFactor = 1f;
    internal Command CachedWeaponGizmo;
    internal string CachedWeaponLabel;

    internal PawnKindDef DisguiseKind => disguiseKind;
    internal ThingDef Weapon => weapon;
    internal ThingDef WeaponStuff => weaponStuff;
    internal bool IsRaidDisguise => def == ChameleonRaidDefOf.GD5ME_RaidDisguise;
    public override bool Visible => IsRaidDisguise && disguiseKind != null;
    public override bool ShouldRemove => disguiseKind == null || base.ShouldRemove || SourceUnavailable;

    internal static bool HasAnyActive => ActiveDisguises.Count > 0 && ReferenceEquals(trackedGame, Current.Game);
    internal static bool HasAnyRaidMembers => RaidMembers.Count > 0 && ReferenceEquals(trackedGame, Current.Game);

    private bool SourceUnavailable
    {
        get
        {
            if (!IsRaidDisguise || raidLeader)
                return false;
            Pawn source = cachedSourceChameleon ?? sourceChameleon?.Target;
            return source is not { Dead: false, Destroyed: false };
        }
    }

    internal static bool Available => ChameleonRaidDefOf.Mech_Chameleon != null
        && ChameleonRaidDefOf.GD5ME_ChameleonDisguise != null
        && ChameleonRaidDefOf.GD5ME_ChameleonDisguiseBlacklist != null;

    internal static void ClearSessionCache()
    {
        ActiveDisguises.Clear();
        RaidMembers.Clear();
        trackedGame = null;
    }

    private static void EnsureTrackingGame()
    {
        Game game = Current.Game;
        if (!ReferenceEquals(trackedGame, game))
        {
            ActiveDisguises.Clear();
            RaidMembers.Clear();
            trackedGame = game;
        }
    }

    private static void EnsureAppearancePools()
    {
        if (cachedAllowedAppearances != null)
            return;

        cachedBlacklist = new HashSet<string>(
            ChameleonRaidDefOf.GD5ME_ChameleonDisguiseBlacklist.pawnKindDefNames, StringComparer.Ordinal);
        List<PawnKindDef> all = DefDatabase<PawnKindDef>.AllDefsListForReading;
        List<PawnKindDef> allowed = new();
        List<PawnKindDef> candidates = new();
        ThingDef chameleonRace = ChameleonRaidDefOf.Mech_Chameleon.race;
        for (int i = 0; i < all.Count; i++)
        {
            PawnKindDef kind = all[i];
            if (kind?.race?.race?.IsMechanoid != true || cachedBlacklist.Contains(kind.defName))
                continue;
            if (!ChameleonDisguiseVisuals.CanDisplay(kind))
                continue;

            allowed.Add(kind);
            if (kind.race != chameleonRace)
                candidates.Add(kind);
        }

        cachedAllowedAppearances = allowed.ToArray();
        cachedDisguiseCandidates = candidates.ToArray();
    }

    // 原版开始生成袭击前确认至少有可用外观，编队尚未确定时不抽取机型。
    internal static PawnKindDef FindAvailableKind()
    {
        EnsureAppearancePools();
        for (int i = 0; i < cachedDisguiseCandidates.Length; i++)
        {
            PawnKindDef kind = cachedDisguiseCandidates[i];
            if (ChameleonDisguiseVisuals.CanResolve(kind))
                return kind;
        }
        return null;
    }

    internal static bool HasAnyRaidAppearance()
    {
        EnsureAppearancePools();
        for (int i = 0; i < cachedAllowedAppearances.Length; i++)
        {
            if (ChameleonDisguiseVisuals.CanResolve(cachedAllowedAppearances[i]))
                return true;
        }
        return false;
    }

    private static PawnKindDef PickRandomResolvable(PawnKindDef[] pool)
    {
        if (pool.Length == 0)
            return null;

        // 先随机探测若干次按需解析材质，避免全员伪装瞬间一次性强载全库所有机械族贴图。
        for (int attempt = 0; attempt < 16; attempt++)
        {
            PawnKindDef picked = pool[Rand.Range(0, pool.Length)];
            if (ChameleonDisguiseVisuals.CanResolve(picked))
                return picked;
        }

        int start = Rand.Range(0, pool.Length);
        for (int i = 0; i < pool.Length; i++)
        {
            PawnKindDef picked = pool[(start + i) % pool.Length];
            if (ChameleonDisguiseVisuals.CanResolve(picked))
                return picked;
        }
        return null;
    }

    private static bool IsDisguiseCandidate(PawnKindDef kind)
    {
        EnsureAppearancePools();
        return kind?.race?.race?.IsMechanoid == true
            && !cachedBlacklist.Contains(kind.defName)
            && kind.race != ChameleonRaidDefOf.Mech_Chameleon.race
            && ChameleonDisguiseVisuals.CanDisplay(kind);
    }

    internal static void ApplyToRaid(Pawn boss, List<Pawn> ordinary)
    {
        EnsureAppearancePools();
        for (int i = 0; i < ordinary.Count; i++)
        {
            Pawn pawn = ordinary[i];
            if (pawn.RaceProps.IsMechanoid && PickRandomResolvable(cachedAllowedAppearances) is { } appearance)
                ApplyTo(pawn, appearance, boss);
        }

        if (PickRandomResolvable(cachedAllowedAppearances) is { } bossAppearance)
            ApplyTo(boss, bossAppearance, boss);
    }

    internal static void ApplyFromRaid(Pawn boss, List<Pawn> ordinary)
    {
        // 从真实队员中抽取，常见机型自然更常被模仿，并保留该队员实际分配到的主武器。
        List<Pawn> candidates = new(ordinary.Count);
        for (int i = 0; i < ordinary.Count; i++)
        {
            Pawn p = ordinary[i];
            if (IsDisguiseCandidate(p?.kindDef))
                candidates.Add(p);
        }
        candidates.Shuffle();
        Pawn sample = null;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (ChameleonDisguiseVisuals.CanResolve(candidates[i].kindDef))
            {
                sample = candidates[i];
                break;
            }
        }
        if (sample == null)
        {
            EnsureAppearancePools();
            PawnKindDef fallback = PickRandomResolvable(cachedDisguiseCandidates);
            if (fallback != null)
                ApplyTo(boss, fallback);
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
        {
            disguise.sourceChameleon = new Verse.WeakReference<Pawn>(raidSource);
            disguise.cachedSourceChameleon = raidSource;
        }

        pawn.health.AddHediff(disguise);
        ChameleonDisguiseVisuals.Refresh(pawn);
    }

    internal static Hediff_ChameleonDisguise For(Pawn pawn)
    {
        if (!HasAnyActive || pawn == null)
            return null;
        return ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise disguise) && disguise.disguiseKind != null
            ? disguise : null;
    }

    internal static PawnKindDef KindFor(Pawn pawn) => For(pawn)?.disguiseKind;

    internal static void NotifyHediffSetCleared(Pawn pawn)
    {
        if (!HasAnyActive || pawn == null)
            return;
        if (ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise disguise))
        {
            ActiveDisguises.Remove(pawn);
            UntrackRaidMember(disguise);
        }
    }

    internal static void NotifyPawnDiscarded(Pawn pawn)
    {
        if (pawn == null || !ReferenceEquals(trackedGame, Current.Game))
            return;

        if (ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise disguise))
        {
            ActiveDisguises.Remove(pawn);
            UntrackRaidMember(disguise);
        }
        if (RaidMembers.ContainsKey(pawn))
            RevealRaidMembers(pawn);
    }

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        Track();
    }

    private void Track()
    {
        if (disguiseKind == null)
            return;

        EnsureTrackingGame();
        ActiveDisguises[pawn] = this;
        cachedSourceChameleon = sourceChameleon?.Target;
        if (cachedSourceChameleon != null)
        {
            if (!RaidMembers.TryGetValue(cachedSourceChameleon, out HashSet<Hediff_ChameleonDisguise> members))
            {
                members = new HashSet<Hediff_ChameleonDisguise>();
                RaidMembers[cachedSourceChameleon] = members;
            }
            members.Add(this);
        }
    }

    private static void UntrackRaidMember(Hediff_ChameleonDisguise disguise)
    {
        Pawn source = disguise.cachedSourceChameleon ?? disguise.sourceChameleon?.Target;
        if (source != null && RaidMembers.TryGetValue(source, out HashSet<Hediff_ChameleonDisguise> members))
        {
            members.Remove(disguise);
            if (members.Count == 0)
                RaidMembers.Remove(source);
        }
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
            cachedSourceChameleon = sourceChameleon?.Target;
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
            if (building is Building_Turret turret && InRange(turret))
            {
                Reveal(map, pawn.Position);
                return;
            }
        }
        List<Thing> beds = map.listerThings.ThingsInGroup(ThingRequestGroup.Bed);
        for (int i = 0; i < beds.Count; i++)
        {
            if (beds[i] is Building_Bed bed && bed.Faction == Faction.OfPlayer
                && bed.def.building.bed_humanlike && !bed.ForPrisoners
                && InRange(bed) && HasColonistOwner(bed))
            {
                Reveal(map, pawn.Position);
                return;
            }
        }
    }

    private static bool HasColonistOwner(Building_Bed bed)
    {
        List<Pawn> owners = bed.OwnersForReading;
        for (int i = 0; i < owners.Count; i++)
        {
            if (owners[i].IsColonist)
                return true;
        }
        return false;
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
        if (!HasAnyRaidMembers || !RaidMembers.TryGetValue(source, out HashSet<Hediff_ChameleonDisguise> members))
            return;

        RaidMembers.Remove(source);
        // 显形回调会触发 PostRemoved，但 source 已从 RaidMembers 移除，枚举安全。
        foreach (Hediff_ChameleonDisguise member in members)
            member.Reveal(null, IntVec3.Invalid);
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        if (HasAnyActive && ActiveDisguises.TryGetValue(pawn, out Hediff_ChameleonDisguise active) && active == this)
            ActiveDisguises.Remove(pawn);
        UntrackRaidMember(this);

        ChameleonDisguiseVisuals.Refresh(pawn);
    }
}
