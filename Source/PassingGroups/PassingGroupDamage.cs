using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingGroups;

[StaticConstructorOnStartup]
internal static class PassingGroupDamage
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly Type ricochetPropertiesType;
    private static readonly Func<CompProperties, bool> readApplyForExplosive;

    static PassingGroupDamage()
    {
        HarmonyHelper.Patch(typeof(Thing).GetMethod(nameof(Thing.TakeDamage)),
            Callback(nameof(BeforeTakeDamage)), Callback(nameof(AfterTakeDamage)));
        HarmonyHelper.Patch(typeof(CompProjectileInterceptor).GetMethod(nameof(CompProjectileInterceptor.CheckIntercept)),
            null, Callback(nameof(AfterProjectileIntercept)));
        PassingGroupTravel.RegisterPatches(HarmonyHelper.Patch);

        if (!ModsConfig.IsActive("qiuci.GD5.Expansion"))
            return;

        // 闪拓的残垣盾可在近战直接伤害进入 TakeDamage 之前完全吸收它。
        Type rampartShield = GenTypes.GetTypeInAnyAssembly("MK3expand.MarchRampartShield");
        MethodInfo absorbMelee = rampartShield?.GetMethod("AbsorbMelee", PrivateInstance,
            [typeof(DamageInfo).MakeByRefType()]);
        if (absorbMelee != null)
            HarmonyHelper.Patch(absorbMelee, null, Callback(nameof(AfterMeleeAbsorbed)));

        // 闪拓的跳弹前置补丁可在爆炸已选中目标后跳过其伤害结算。
        ricochetPropertiesType = GenTypes.GetTypeInAnyAssembly("MK3expand.CompProperties_Ricochet");
        FieldInfo field = ricochetPropertiesType?.GetField("applyForExplosive");
        if (field != null && field.FieldType == typeof(bool))
        {
            ParameterExpression param = Expression.Parameter(typeof(CompProperties), "props");
            readApplyForExplosive = Expression.Lambda<Func<CompProperties, bool>>(
                Expression.Field(Expression.Convert(param, ricochetPropertiesType), field), param).Compile();
            HarmonyHelper.Patch(typeof(DamageWorker).GetMethod("ExplosionDamageThing", PrivateInstance),
                null, Callback(nameof(AfterExplosionRicochet)));
        }
    }

    private static MethodInfo Callback(string name) => typeof(PassingGroupDamage).GetMethod(name, PrivateStatic);

    private static LordJob_PassingGroup GetAttackedGroup(Thing target, Thing instigator)
    {
        if (target is Pawn { Spawned: true, Dead: false } pawn && instigator?.Faction?.IsPlayer == true)
            return pawn.GetLord()?.LordJob as LordJob_PassingGroup;

        return null;
    }

    private static void BeforeTakeDamage(Thing __instance, DamageInfo dinfo, out LordJob_PassingGroup __state)
    {
        if (!LordJob_PassingGroup.HasActiveTransit)
        {
            __state = null;
            return;
        }

        // 结算可能击倒或杀死被击中的队员，先记录它所属的队伍。
        __state = dinfo.Amount > 0f && dinfo.Def?.consideredHelpful == false
            ? GetAttackedGroup(__instance, dinfo.Instigator)
            : null;
    }

    private static void AfterTakeDamage(LordJob_PassingGroup __state, bool __runOriginal)
    {
        // 伤害已命中目标，EMP、装甲挡下的伤害和个人护盾吸收也在这个入口结算。
        if (__runOriginal && __state != null)
            __state.NotifyPlayerAttack();
    }

    private static void AfterProjectileIntercept(CompProjectileInterceptor __instance, Projectile projectile, bool __result)
    {
        if (__result && LordJob_PassingGroup.HasActiveTransit && projectile.DamageDef?.consideredHelpful == false)
            GetAttackedGroup(__instance.parent, projectile.Launcher)?.NotifyPlayerAttack();
    }

    private static void AfterMeleeAbsorbed(CompProjectileInterceptor __instance, DamageInfo dinfo, bool __result)
    {
        if (__result && LordJob_PassingGroup.HasActiveTransit)
            GetAttackedGroup(__instance.parent, dinfo.Instigator)?.NotifyPlayerAttack();
    }

    private static void AfterExplosionRicochet(
        Explosion explosion, Thing t, List<Thing> damagedThings, List<Thing> ignoredThings, bool __runOriginal)
    {
        if (__runOriginal || !LordJob_PassingGroup.HasActiveTransit
            || explosion.damType.consideredHelpful || (!explosion.damageFalloff && explosion.damAmount <= 0))
            return;

        LordJob_PassingGroup group = GetAttackedGroup(t, explosion.instigator);
        if (group == null || damagedThings.Contains(t) || ignoredThings?.Contains(t) == true)
            return;

        List<ThingComp> comps = ((Pawn)t).AllComps;
        for (int i = 0; i < comps.Count; i++)
        {
            CompProperties props = comps[i].props;
            if (props != null && props.GetType() == ricochetPropertiesType && readApplyForExplosive(props))
            {
                group.NotifyPlayerAttack();
                return;
            }
        }
    }
}
