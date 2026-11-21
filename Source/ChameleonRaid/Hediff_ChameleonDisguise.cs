using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class Hediff_ChameleonDisguise : Hediff
{
    private const int RevealDistance = 20;
    private PawnKindDef disguiseKind;
    private ThingDef weapon;
    private ThingDef weaponStuff;
    private IntVec3 lastCheckedCell = IntVec3.Invalid;

    internal PawnKindDef DisguiseKind => disguiseKind;
    internal ThingDef Weapon => weapon;
    internal ThingDef WeaponStuff => weaponStuff;
    public override bool Visible => false;
    public override bool ShouldRemove => disguiseKind == null || base.ShouldRemove;

    internal static bool Available => ChameleonRaidDefOf.Mech_Chameleon != null
        && ChameleonRaidDefOf.GD5ME_ChameleonDisguise != null;

    // 原版开始生成袭击前确认至少有可用外观，编队尚未确定时不抽取机型。
    internal static PawnKindDef FindAvailableKind() => DefDatabase<PawnKindDef>.AllDefsListForReading
        .FirstOrDefault(kind => IsDisguiseCandidate(kind) && ChameleonDisguiseVisuals.CanResolve(kind));

    private static bool IsDisguiseCandidate(PawnKindDef kind) => kind?.race?.race?.IsMechanoid == true
        && kind.race != ChameleonRaidDefOf.Mech_Chameleon.race && ChameleonDisguiseVisuals.CanDisplay(kind);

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

    internal static void ApplyTo(Pawn boss, PawnKindDef disguiseKind)
    {
        ThingDef primary = ChameleonDisguiseWeapons.ChooseFor(disguiseKind, out ThingDef stuff);
        ApplyAppearance(boss, disguiseKind, primary, stuff);
    }

    private static void ApplyAppearance(Pawn boss, PawnKindDef kind, ThingDef primary, ThingDef stuff)
    {
        var disguise = (Hediff_ChameleonDisguise)HediffMaker.MakeHediff(ChameleonRaidDefOf.GD5ME_ChameleonDisguise, boss);
        disguise.disguiseKind = kind;
        disguise.weapon = primary;
        disguise.weaponStuff = stuff;
        boss.health.AddHediff(disguise);
        ChameleonDisguiseVisuals.Refresh(boss);
    }

    internal static Hediff_ChameleonDisguise For(Pawn pawn)
    {
        return pawn != null && pawn.kindDef == ChameleonRaidDefOf.Mech_Chameleon
            ? pawn.health?.hediffSet?.GetFirstHediff<Hediff_ChameleonDisguise>() : null;
    }

    internal static PawnKindDef KindFor(Pawn pawn) => For(pawn)?.disguiseKind;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref disguiseKind, "disguiseKind");
        Scribe_Defs.Look(ref weapon, "disguiseWeapon");
        Scribe_Defs.Look(ref weaponStuff, "disguiseWeaponStuff");
    }

    public override void PostTick()
    {
        // 移动时逐格判定；停在原地时也能识别刚建成的炮塔和新分配的床位。
        if (!pawn.Spawned || (pawn.Position == lastCheckedCell && !pawn.IsHashIntervalTick(30)))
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
        if (disguiseKind == null)
            return;

        string disguiseLabel = disguiseKind.label;
        disguiseKind = null;
        pawn.health.RemoveHediff(this);
        Thing target = pawn.Dead ? pawn.Corpse : pawn;
        LookTargets targets = target?.Spawned == true ? new LookTargets(target) : new LookTargets(hitCell, map);
        IncidentDef incident = ChameleonRaidDefOf.GD5ME_ChameleonRaid;
        Find.LetterStack.ReceiveLetter(incident.letterLabel, incident.letterText.Formatted(disguiseLabel.Named("DISGUISE")),
            LetterDefOf.ThreatBig, targets);
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        ChameleonDisguiseVisuals.Refresh(pawn);
    }
}
