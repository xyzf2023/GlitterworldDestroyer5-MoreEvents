using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeaponVisuals
{
    private static readonly ConditionalWeakTable<Hediff_ChameleonDisguise, ThingWithComps> DrawWeapons = new();

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        patch(typeof(PawnRenderUtility).GetMethod(nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras)),
            typeof(ChameleonDisguiseWeaponVisuals).GetMethod(nameof(DrawDisguisedEquipment),
                BindingFlags.Static | BindingFlags.NonPublic), null);
    }

    private static bool DrawDisguisedEquipment(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
    {
        if (!pawn.Spawned || pawn.Dead || flags.FlagSet(PawnRenderFlags.Portrait)
            || Hediff_ChameleonDisguise.For(pawn) is not { DisguiseKind: not null } disguise)
            return true;

        if (disguise.IsRaidDisguise && pawn.CurJob?.def?.neverShowWeapon == false
            && !flags.FlagSet(PawnRenderFlags.NeverAimWeapon)
            && pawn.stances?.curStance is Stance_Busy { neverAimWeapon: false, focusTarg.IsValid: true } stance
            && pawn.equipment?.Primary is { def.IsRangedWeapon: true } realWeapon
            && stance.verb is { IsMeleeAttack: false } verb && verb.EquipmentSource == realWeapon
            && IsMeleeAppearance(disguise))
            return true;

        if (disguise.Weapon is { graphicData: not null, defName: not "Gun_SeedreaperMaw" }
            && pawn.CurJob?.def?.neverShowWeapon == false)
        {
            DrawWeapon(pawn, drawPos, facing, flags, disguise);
        }

        if (pawn.apparel != null)
        {
            foreach (Apparel apparel in pawn.apparel.WornApparel)
                apparel.DrawWornExtras();
        }
        return false;
    }

    private static bool IsMeleeAppearance(Hediff_ChameleonDisguise disguise)
    {
        PawnKindDef kind = disguise.DisguiseKind;
        ThingDef race = kind?.race;
        if (race == null || race.Verbs.Exists(verb => !verb.IsMeleeAttack))
            return false;

        // 无武器不等于近战：有武器标签的机型可能原本使用远程武器。
        return disguise.Weapon != null ? disguise.Weapon.IsMeleeWeapon
            : kind.weaponTags.NullOrEmpty() && !race.tools.NullOrEmpty();
    }

    private static void DrawWeapon(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags,
        Hediff_ChameleonDisguise disguise)
    {
        Stance_Busy stance = pawn.stances?.curStance as Stance_Busy;
        bool aiming = !flags.FlagSet(PawnRenderFlags.NeverAimWeapon)
            && stance is { neverAimWeapon: false, focusTarg.IsValid: true };
        bool carryOpenly = PawnRenderUtility.CarryWeaponOpenly(pawn);
        if (!aiming && !carryOpenly)
            return;

        ThingWithComps weapon = DrawWeapons.GetValue(disguise, CreateDrawWeapon);
        var stages = disguise.DisguiseKind.race.race.lifeStageAges;
        float distanceFactor = stages is { Count: > 0 } ? stages[^1].def.equipmentDrawDistanceFactor : 1f;
        if (carryOpenly && weapon.def.GetModExtension<ModExtension_WeaponDrawOffset>() is { } offsets)
        {
            // GD5 通过装备容器定位持有者，绘图用物件没有容器，直接沿用该武器的四向偏移。
            drawPos += facing.AsInt switch
            {
                0 => offsets.offsetNorth,
                1 => offsets.offsetEast,
                2 => offsets.offsetSouth,
                _ => offsets.offsetWest
            };
        }

        if (aiming)
        {
            LocalTargetInfo target = stance.focusTarg;
            Vector3 targetPos = target.HasThing ? target.Thing.DrawPos : target.Cell.ToVector3Shifted();
            Vector3 delta = targetPos - pawn.DrawPos;
            float angle = delta.MagnitudeHorizontalSquared() > 0.001f ? delta.AngleFlat() : 0f;
            angle = pawn.CurrentEffectiveVerb?.AimAngleOverride ?? angle;
            drawPos += new Vector3(0f, 0f, 0.4f + weapon.def.equippedDistanceOffset)
                .RotatedBy(angle) * distanceFactor;
            PawnRenderUtility.DrawEquipmentAiming(weapon, drawPos, angle);
        }
        else
        {
            PawnRenderUtility.DrawCarriedWeapon(weapon, drawPos, facing, distanceFactor);
        }
    }

    private static ThingWithComps CreateDrawWeapon(Hediff_ChameleonDisguise disguise)
    {
        // 仅让原版绘制接口读取武器 Def 和材质，不初始化武器组件或登记物件。
        var weapon = new ThingWithComps { def = disguise.Weapon };
        weapon.SetStuffDirect(disguise.WeaponStuff);
        return weapon;
    }
}
