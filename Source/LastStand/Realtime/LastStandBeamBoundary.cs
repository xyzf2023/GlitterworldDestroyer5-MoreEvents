using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.LastStand;

[StaticConstructorOnStartup]
internal static class LastStandBeamBoundary
{
    static LastStandBeamBoundary()
    {
        LastStandPatches.Register(typeof(Verb_ShootBeam).GetMethod(nameof(Verb_ShootBeam.BurstingTick)),
            transpiler: typeof(LastStandBeamBoundary).GetMethod(nameof(CreateBeamTranspiler),
                BindingFlags.Static | BindingFlags.NonPublic));
    }

    private static MethodInfo CreateBeamTranspiler(MethodBase original)
    {
        return typeof(LastStandBeamBoundary).GetMethod(nameof(ReplaceEffectPosition),
            BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(LastStandPatches.InstructionType);
    }

    // 原版效果每刻读取两次插值坐标，两处需要使用同一个终点，伤害照常使用原始轨迹。
    private static IEnumerable<T> ReplaceEffectPosition<T>(IEnumerable<T> instructions)
    {
        FieldInfo operand = typeof(T).GetField("operand");
        FieldInfo opcode = typeof(T).GetField("opcode");
        MethodInfo original = typeof(Verb_ShootBeam).GetProperty(nameof(Verb_ShootBeam.InterpolatedPosition)).GetMethod;
        MethodInfo replacement = typeof(LastStandBeamBoundary).GetMethod(nameof(EffectPosition),
            BindingFlags.Static | BindingFlags.NonPublic);
        bool replaced = false;
        foreach (T instruction in instructions)
        {
            if (Equals(operand.GetValue(instruction), original))
            {
                opcode.SetValue(instruction, OpCodes.Call);
                operand.SetValue(instruction, replacement);
                replaced = true;
            }
            yield return instruction;
        }
        if (!replaced)
            throw new InvalidOperationException("未找到原版光束效果读取的插值坐标。");
    }

    private static Vector3 EffectPosition(Verb_ShootBeam beam)
    {
        Vector3 end = beam.InterpolatedPosition;
        Thing caster = beam.caster;
        Map map = caster.Map;
        if (map?.Parent is not LastStandSite { RealtimeBattlefield: true } || end.InBounds(map))
            return end;

        // 光束扫过图外时，沿原方向收至最先碰到的地图边界，供原版视线和末端效果使用。
        Vector3 start = caster.Position.ToVector3Shifted();
        IntVec3 size = map.Size;
        float fraction = MathF.Min(EdgeFraction(start.x, end.x, size.x), EdgeFraction(start.z, end.z, size.z));
        return start + (end - start) * fraction;
    }

    private static float EdgeFraction(float start, float end, int size)
    {
        // 留出少量余量，避免坐标取整后落入图外的第一格。
        const float inset = 0.01f;
        if (end < 0f)
            return (start - inset) / (start - end);
        if (end >= size)
            return (size - inset - start) / (end - start);
        return 1f;
    }
}
