using System;
using System.Collections.Generic;
using System.Reflection;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeaponVisuals
{
    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        patch(typeof(PawnRenderUtility).GetMethod(nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras)),
            typeof(ChameleonDisguiseWeaponVisuals).GetMethod(nameof(DrawDisguisedEquipment),
                BindingFlags.Static | BindingFlags.NonPublic), null);
    }

    private static bool DrawDisguisedEquipment(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || !pawn.Spawned || pawn.Dead
            || flags.FlagSet(PawnRenderFlags.Portrait)
            || Hediff_ChameleonDisguise.For(pawn) is not { } disguise)
            return true;

        bool showWeapon = pawn.CurJob?.def?.neverShowWeapon == false;
        Stance_Busy stance = pawn.stances?.curStance as Stance_Busy;
        bool aiming = !flags.FlagSet(PawnRenderFlags.NeverAimWeapon)
            && stance is { neverAimWeapon: false, focusTarg.IsValid: true };

        if (disguise.IsRaidDisguise && showWeapon && aiming
            && pawn.equipment?.Primary is { def.IsRangedWeapon: true } realWeapon
            && stance.verb is { IsMeleeAttack: false } verb && verb.EquipmentSource == realWeapon
            && IsMeleeAppearance(disguise))
            return true;

        if (showWeapon && disguise.Weapon is { graphicData: not null, defName: not "Gun_SeedreaperMaw" })
        {
            DrawWeapon(pawn, drawPos, facing, aiming, stance, disguise);
        }

        if (pawn.apparel != null)
        {
            List<Apparel> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
                worn[i].DrawWornExtras();
        }
        return false;
    }

    private static bool IsMeleeAppearance(Hediff_ChameleonDisguise disguise)
    {
        if (disguise.MeleeAppearanceResolved)
            return disguise.CachedIsMeleeAppearance;

        PawnKindDef kind = disguise.DisguiseKind;
        ThingDef race = kind?.race;
        bool melee = false;
        if (race != null)
        {
            bool hasRangedVerb = false;
            List<VerbProperties> verbs = race.Verbs;
            for (int i = 0; i < verbs.Count; i++)
            {
                if (!verbs[i].IsMeleeAttack)
                {
                    hasRangedVerb = true;
                    break;
                }
            }
            if (!hasRangedVerb)
            {
                // 无武器不等于近战：有武器标签的机型可能原本使用远程武器。
                melee = disguise.Weapon != null ? disguise.Weapon.IsMeleeWeapon
                    : kind.weaponTags.NullOrEmpty() && !race.tools.NullOrEmpty();
            }
        }

        disguise.CachedIsMeleeAppearance = melee;
        disguise.MeleeAppearanceResolved = true;
        return melee;
    }

    private static void DrawWeapon(Pawn pawn, Vector3 drawPos, Rot4 facing, bool aiming, Stance_Busy stance,
        Hediff_ChameleonDisguise disguise)
    {
        bool carryOpenly = PawnRenderUtility.CarryWeaponOpenly(pawn);
        if (!aiming && !carryOpenly)
            return;

        ThingWithComps weapon = disguise.CachedDrawWeapon ??= CreateDrawWeapon(disguise);
        if (!disguise.WeaponDrawMetricsResolved)
        {
            var stages = disguise.DisguiseKind.race.race.lifeStageAges;
            disguise.CachedWeaponDistanceFactor = stages is { Count: > 0 } ? stages[^1].def.equipmentDrawDistanceFactor : 1f;
            disguise.CachedWeaponDrawOffset = weapon.def.GetModExtension<ModExtension_WeaponDrawOffset>();
            disguise.WeaponDrawMetricsResolved = true;
        }

        float distanceFactor = disguise.CachedWeaponDistanceFactor;
        if (carryOpenly && disguise.CachedWeaponDrawOffset is { } offsets)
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
