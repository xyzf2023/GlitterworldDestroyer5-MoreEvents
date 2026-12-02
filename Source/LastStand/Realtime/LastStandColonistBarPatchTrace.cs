using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading;

namespace xyzf.GD5ME.LastStand;

// 每次枚举只观察这一轮转译器实际收到的操作数，避免重新枚举时触发上游转译器。
internal sealed class LastStandColonistBarPatchTrace(Type instructionType, MethodInfo getter)
{
    private static int nextPass;
    private readonly int pass = Interlocked.Increment(ref nextPass);
    private readonly FieldInfo opcodeField = instructionType.GetField("opcode");
    private readonly List<(int Index, OpCode? Opcode, object Operand)> inputs = [];
    private int instructions, calls;
    private bool matchedGetter;

    internal void Observe<T>(T instruction, object operand, bool matched)
    {
        matchedGetter |= matched;
        if (matchedGetter)
            return;
        int index = instructions++;
        OpCode? opcode = opcodeField?.GetValue(instruction) as OpCode?;
        bool isCall = opcode == OpCodes.Call || opcode == OpCodes.Callvirt || opcode == OpCodes.Calli;
        if (isCall)
            calls++;

        // 比较器也会检查 ldftn 等指令。保留方法操作数及无法识别的操作码，供失败时逐项核对。
        if (isCall || opcode?.OperandType == OperandType.InlineMethod || operand is MethodInfo || !opcode.HasValue)
            inputs.Add((index, opcode, operand));
    }

    internal void Report()
    {
        if (matchedGetter)
            return;

        var text = new StringBuilder("[GD5ME]背水一战 Find.Maps 补丁启用失败。这可能由于MOD冲突。\n");
        text.Append($"  殖民者栏诊断：第 {pass} 轮，状态=未匹配，指令数={instructions}，调用数={calls}，匹配数=0。");
        text.Append("\n  预期方法 ").Append(Describe(getter));
        foreach (var input in inputs)
        {
            text.Append("\n  输入指令[").Append(input.Index).Append("] ").Append(input.Opcode?.Name ?? "未知指令")
                .Append(" 匹配=否 ").Append(Describe(input.Operand));
        }
        HarmonyPatchInitialization.WarnPatchFailed(text.ToString());
    }

    private string Describe(object operand)
    {
        string operandType = operand?.GetType().FullName ?? "空";
        if (operand is not MethodBase method)
            return $"操作数类型={operandType} 目标=未知";

        return $"操作数类型={operandType} 目标={Read(() => method.DeclaringType?.FullName)}::{Read(method.ToString)}"
            + $" 反射类型={Read(() => method.ReflectedType?.FullName)}"
            + $" 模块={Read(() => method.Module.ScopeName)} 模块版本标识={Read(() => method.Module.ModuleVersionId.ToString())}"
            + $" 元数据令牌={Read(() => $"0x{method.MetadataToken:X8}")}"
            + $" 同一方法对象={YesNo(ReferenceEquals(method, getter))}"
            + $" 同一模块={Read(() => YesNo(ReferenceEquals(method.Module, getter.Module)))}"
            + $" 同一方法句柄={Read(() => YesNo(method.MethodHandle.Value == getter.MethodHandle.Value))}"
            + $" 同一声明类型={Read(() => YesNo(ReferenceEquals(method.DeclaringType, getter.DeclaringType)))}"
            + $" 同一反射类型={Read(() => YesNo(ReferenceEquals(method.ReflectedType, getter.ReflectedType)))}";
    }

    private static string YesNo(bool value) => value ? "是" : "否";

    // 动态方法等操作数可能不提供令牌或句柄。逐项保留未知原因，继续输出其余诊断信息。
    private static string Read(Func<string> read)
    {
        try { return read() ?? "空"; }
        catch (Exception exception) { return $"未知（{exception.GetType().Name}）"; }
    }
}
