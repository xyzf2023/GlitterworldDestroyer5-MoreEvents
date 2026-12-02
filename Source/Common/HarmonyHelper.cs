using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace xyzf.GD5ME;

// 统一封装运行时 Harmony 补丁注册，避免各模块重复反射查找 0Harmony 并创建多个 Harmony 实例。
internal static class HarmonyHelper
{
    private static readonly Type HarmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: true);
    private static readonly Type MethodType = HarmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", throwOnError: true);
    private static readonly object Harmony = Activator.CreateInstance(HarmonyType, "xyzf.gd5.moreevents");
    private static readonly MethodInfo PatchMethod = HarmonyType.GetMethod("Patch",
        [typeof(MethodBase), MethodType, MethodType, MethodType, MethodType]);

    internal static readonly Type InstructionType = HarmonyType.Assembly.GetType("HarmonyLib.CodeInstruction", throwOnError: true);

    internal static void Patch(MethodBase target, MethodInfo prefix = null, MethodInfo postfix = null,
        MethodInfo transpiler = null, MethodInfo finalizer = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        PatchMethod.Invoke(Harmony, [target, Wrap(prefix), Wrap(postfix), Wrap(transpiler), Wrap(finalizer)]);
    }

    internal static void Patch(MethodBase target, MethodInfo prefix, MethodInfo postfix) =>
        Patch(target, prefix, postfix, null);

    internal static IEnumerable<T> ReplaceMethodCall<T>(IEnumerable<T> instructions, MethodInfo original,
        MethodInfo replacement, string errorIfMissing, bool forceCallOpcode = false,
        Action<T, object, bool> onCompared = null, Action onCompleted = null)
    {
        FieldInfo operand = typeof(T).GetField("operand");
        FieldInfo opcode = forceCallOpcode ? typeof(T).GetField("opcode") : null;
        bool replaced = false;
        foreach (T instruction in instructions)
        {
            object input = operand.GetValue(instruction);
            bool matches = Equals(input, original);
            onCompared?.Invoke(instruction, input, matches);
            if (matches)
            {
                opcode?.SetValue(instruction, OpCodes.Call);
                operand.SetValue(instruction, replacement);
                replaced = true;
            }
            yield return instruction;
        }
        onCompleted?.Invoke();
        if (!replaced && errorIfMissing != null)
            throw new InvalidOperationException(errorIfMissing);
    }

    private static object Wrap(MethodInfo method) =>
        method == null ? null : Activator.CreateInstance(MethodType, method);
}

// 统一在原版退出到主菜单或切换存档清理地图与世界时释放所有模块级静态会话缓存，避免强引用旧 Game。
[HarmonyPatchOnStartup]
internal static class SessionCacheCleanup
{
    static SessionCacheCleanup()
    {
        MethodInfo clear = typeof(Verse.Profile.MemoryUtility).GetMethod(
            nameof(Verse.Profile.MemoryUtility.ClearAllMapsAndWorld),
            BindingFlags.Static | BindingFlags.Public);
        MethodInfo postfix = typeof(SessionCacheCleanup).GetMethod(
            nameof(ClearAllSessionCaches),
            BindingFlags.Static | BindingFlags.NonPublic);
        HarmonyHelper.Patch(clear, postfix: postfix);
    }

    private static void ClearAllSessionCaches()
    {
        LastStand.LastStandEnvironment.ClearSessionCache();
        PassingGroups.LordJob_PassingGroup.ClearSessionCache();
        ChameleonRaid.Hediff_ChameleonDisguise.ClearSessionCache();
        HostileMechRefits.HostileMechRefitWorld.ClearSessionCache();
    }
}
