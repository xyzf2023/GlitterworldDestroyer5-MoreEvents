using System;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CropThief;

[StaticConstructorOnStartup]
internal static class CropThiefDamage
{
    private const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Callbacks = BindingFlags.Static | BindingFlags.NonPublic;

    [ThreadStatic]
    private static HitScope currentHit;

    static CropThiefDamage()
    {
        if (!ModsConfig.IsActive("jixuanming.mechfusion.onepointsix"))
            return;

        MethodInfo finish = Callback(nameof(FinishHit));
        HarmonyHelper.Patch(typeof(Thing).GetMethod(nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
            Callback(nameof(BeforeDamage)), Callback(nameof(AfterDamage)), finalizer: finish);
        HarmonyHelper.Patch(typeof(Bullet).GetMethod("Impact", InstanceMethod, [typeof(Thing), typeof(bool)]),
            prefix: Callback(nameof(BeforeBulletImpact)), finalizer: finish);
        HarmonyHelper.Patch(typeof(Verb_MeleeAttack).GetMethod("TryCastShot", InstanceMethod, []),
            prefix: Callback(nameof(BeforeMeleeAttack)), finalizer: finish);
        HarmonyHelper.Patch(typeof(Verb_MeleeApplyHediff).GetMethod("ApplyMeleeDamageToTarget", InstanceMethod, [typeof(LocalTargetInfo)]),
            postfix: Callback(nameof(AfterMeleeHediff)));
    }

    private static MethodInfo Callback(string name) => typeof(CropThiefDamage).GetMethod(name, Callbacks);

    private static void BeforeDamage(Thing __instance, DamageInfo dinfo, out HitScope __state)
    {
        __state = dinfo.Amount > 0f && dinfo.Def?.consideredHelpful == false
            ? BeginHit(__instance as Pawn)
            : null;
    }

    private static void AfterDamage(HitScope __state, bool __runOriginal)
    {
        // 装甲、个人护盾和 EMP 都可能以零伤害结算，命中由伤害入口确认。
        if (__state != null && __runOriginal)
            __state.Landed = true;
    }

    private static void BeforeBulletImpact(Thing hitThing, out HitScope __state) =>
        __state = BeginHit(hitThing as Pawn);

    private static void BeforeMeleeAttack(Verb_MeleeAttack __instance, out HitScope __state) =>
        __state = BeginHit(__instance.CurrentTarget.Pawn);

    private static void AfterMeleeHediff(DamageWorker.DamageResult __result)
    {
        if (__result?.hitThing is Pawn pawn && __result.hediffs?.Any(hediff => hediff?.def?.isBad == true) == true)
            NotifyHit(pawn);
    }

    private static HitScope BeginHit(Pawn pawn)
    {
        if (pawn is not { Spawned: true, Dead: false, Destroyed: false } || !CropThiefDeparture.IsCropThief(pawn))
            return null;

        currentHit = new HitScope(pawn, currentHit);
        return currentHit;
    }

    private static Exception FinishHit(HitScope __state, Exception __exception)
    {
        if (__state != null && currentHit == __state)
        {
            currentHit = __state.Parent;
            if (__state.Landed && __exception == null)
                NotifyHit(__state.Pawn);
        }

        return __exception;
    }

    private static void NotifyHit(Pawn pawn)
    {
        // 子弹和近战都可能在同一击内追加伤害，等这一击的所有伤害结算后再起飞。
        for (HitScope hit = currentHit; hit != null; hit = hit.Parent)
        {
            if (hit.Pawn != pawn)
                continue;

            hit.Landed = true;
            return;
        }

        CropThiefDeparture.TryLeave(pawn);
    }

    private sealed class HitScope(Pawn pawn, HitScope parent)
    {
        internal readonly Pawn Pawn = pawn;
        internal readonly HitScope Parent = parent;
        internal bool Landed;
    }
}
