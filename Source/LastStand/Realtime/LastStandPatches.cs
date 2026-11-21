using System;
using System.Reflection;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandPatches
{
    private static readonly Type HarmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", true);
    private static readonly Type MethodType = HarmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod", true);
    private static readonly object Harmony = Activator.CreateInstance(HarmonyType, "xyzf.gd5.moreevents.laststand");
    private static readonly MethodInfo Patch = HarmonyType.GetMethod("Patch",
        [typeof(MethodBase), MethodType, MethodType, MethodType, MethodType]);
    internal static Type InstructionType => HarmonyType.Assembly.GetType("HarmonyLib.CodeInstruction", true);

    internal static void Register(MethodBase target, MethodInfo prefix = null, MethodInfo postfix = null,
        MethodInfo transpiler = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        Patch.Invoke(Harmony, [target, Wrap(prefix), Wrap(postfix), Wrap(transpiler), null]);
    }

    private static object Wrap(MethodInfo method) => method == null ? null : Activator.CreateInstance(MethodType, method);
}
