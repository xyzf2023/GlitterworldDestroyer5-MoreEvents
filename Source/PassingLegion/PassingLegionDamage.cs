using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.PassingLegion;

[StaticConstructorOnStartup]
internal static class PassingLegionDamage
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly FieldInfo ricochetAppliesToExplosions;

    static PassingLegionDamage()
    {
        if (!ModsConfig.IsActive("qiuci.GD5.Expansion"))
            return;

        // 沿用本项目的 Harmony 注册方式，从游戏已加载的程序集获取 API。
        Type harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
        Type harmonyMethodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
        object harmony = Activator.CreateInstance(harmonyType, "xyzf.gd5.moreevents.passinglegion");
        MethodInfo patch = harmonyType.GetMethod("Patch",
            [typeof(MethodBase), harmonyMethodType, harmonyMethodType, harmonyMethodType, harmonyMethodType]);

        Register(typeof(Thing).GetMethod(nameof(Thing.TakeDamage)),
            Callback(nameof(BeforeTakeDamage)), Callback(nameof(AfterTakeDamage)));
        Register(typeof(CompProjectileInterceptor).GetMethod(nameof(CompProjectileInterceptor.CheckIntercept)),
            null, Callback(nameof(AfterProjectileIntercept)));

        // 闪拓的残垣盾可在近战直接伤害进入 TakeDamage 之前完全吸收它。
        Type rampartShield = GenTypes.GetTypeInAnyAssembly("MK3expand.MarchRampartShield");
        MethodInfo absorbMelee = rampartShield?.GetMethod("AbsorbMelee", PrivateInstance,
            [typeof(DamageInfo).MakeByRefType()]);
        if (absorbMelee != null)
            Register(absorbMelee, null, Callback(nameof(AfterMeleeAbsorbed)));

        // 闪拓的跳弹前置补丁可在爆炸已选中目标后跳过其伤害结算。
        Type ricochetProperties = GenTypes.GetTypeInAnyAssembly("MK3expand.CompProperties_Ricochet");
        ricochetAppliesToExplosions = ricochetProperties?.GetField("applyForExplosive");
        if (ricochetAppliesToExplosions != null)
        {
            Register(typeof(DamageWorker).GetMethod("ExplosionDamageThing", PrivateInstance),
                null, Callback(nameof(AfterExplosionRicochet)));
        }

        PassingLegionTravel.RegisterPatches(Register);

        void Register(MethodBase original, MethodInfo prefix, MethodInfo postfix)
        {
            object harmonyPrefix = prefix == null ? null : Activator.CreateInstance(harmonyMethodType, prefix);
            object harmonyPostfix = postfix == null ? null : Activator.CreateInstance(harmonyMethodType, postfix);
            patch.Invoke(harmony, [original, harmonyPrefix, harmonyPostfix, null, null]);
        }
    }

    private static MethodInfo Callback(string name) => typeof(PassingLegionDamage).GetMethod(name, PrivateStatic);

    private static LordJob_PassingLegion GetAttackedLegion(Thing target, Thing instigator)
    {
        if (target is Pawn { Spawned: true, Dead: false } pawn && instigator?.Faction?.IsPlayer == true)
            return pawn.GetLord()?.LordJob as LordJob_PassingLegion;

        return null;
    }

    private static void BeforeTakeDamage(Thing __instance, DamageInfo dinfo, out LordJob_PassingLegion __state)
    {
        // 结算可能击倒或杀死被击中的队员，先记录它所属的队伍。
        __state = dinfo.Amount > 0f && dinfo.Def?.consideredHelpful == false
            ? GetAttackedLegion(__instance, dinfo.Instigator)
            : null;
    }

    private static void AfterTakeDamage(LordJob_PassingLegion __state, bool __runOriginal)
    {
        // 伤害已命中目标，EMP、装甲挡下的伤害和个人护盾吸收也在这个入口结算。
        if (__runOriginal)
            __state?.NotifyPlayerAttack();
    }

    private static void AfterProjectileIntercept(CompProjectileInterceptor __instance, Projectile projectile, bool __result)
    {
        if (__result && projectile.DamageDef?.consideredHelpful == false)
            GetAttackedLegion(__instance.parent, projectile.Launcher)?.NotifyPlayerAttack();
    }

    private static void AfterMeleeAbsorbed(CompProjectileInterceptor __instance, DamageInfo dinfo, bool __result)
    {
        if (__result)
            GetAttackedLegion(__instance.parent, dinfo.Instigator)?.NotifyPlayerAttack();
    }

    private static void AfterExplosionRicochet(
        Explosion explosion, Thing t, List<Thing> damagedThings, List<Thing> ignoredThings, bool __runOriginal)
    {
        if (__runOriginal || explosion.damType.consideredHelpful || (!explosion.damageFalloff && explosion.damAmount <= 0))
            return;

        LordJob_PassingLegion legion = GetAttackedLegion(t, explosion.instigator);
        if (legion == null || damagedThings.Contains(t) || ignoredThings?.Contains(t) == true)
            return;

        foreach (ThingComp comp in ((Pawn)t).AllComps)
        {
            if (comp.props?.GetType() == ricochetAppliesToExplosions.DeclaringType
                && ricochetAppliesToExplosions.GetValue(comp.props) is true)
            {
                legion.NotifyPlayerAttack();
                return;
            }
        }
    }
}
