using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading;
using Verse;

namespace xyzf.GD5ME.LastStand;

// 每次枚举只观察这一轮转译器实际收到的操作数，避免重新枚举时触发上游转译器。
internal sealed class LastStandColonistBarPatchTrace(Type instructionType, MethodInfo getter)
{
    private static int nextPass;
    private readonly int pass = Interlocked.Increment(ref nextPass);
    private readonly FieldInfo opcodeField = instructionType.GetField("opcode");
    private readonly List<(int Index, OpCode? Opcode, object Operand, bool Matched)> inputs = [];
    private int instructions, calls, matches;

    internal void Observe<T>(T instruction, object operand, bool matched)
    {
        int index = instructions++;
        OpCode? opcode = opcodeField?.GetValue(instruction) as OpCode?;
        bool isCall = opcode == OpCodes.Call || opcode == OpCodes.Callvirt || opcode == OpCodes.Calli;
        if (isCall)
            calls++;
        if (matched)
            matches++;

        // 比较器也会检查 ldftn 等指令。保留方法操作数及无法识别的操作码，供失败时逐项核对。
        if (isCall || opcode?.OperandType == OperandType.InlineMethod || operand is MethodInfo || matched || !opcode.HasValue)
            inputs.Add((index, opcode, operand, matched));
    }

    internal void Report()
    {
        string status = matches > 0 ? "matched" : "missing";
        var text = new StringBuilder($"[GD5ME.LastStand.ColonistBar] pass={pass} status={status} instructions={instructions} calls={calls} matches={matches}");
        text.Append("\n  expected ").Append(Describe(getter));
        foreach (var input in inputs)
        {
            if (matches > 0 && !input.Matched)
                continue;
            text.Append("\n  input[").Append(input.Index).Append("] ").Append(input.Opcode?.Name ?? "unknown")
                .Append(" equals=").Append(input.Matched).Append(' ').Append(Describe(input.Operand));
        }
        if (matches > 0)
            Log.Message(text.ToString());
        else
            Log.Warning(text.ToString());
    }

    private string Describe(object operand)
    {
        string operandType = operand?.GetType().FullName ?? "null";
        if (operand is not MethodBase method)
            return $"operandType={operandType} target=unknown";

        return $"operandType={operandType} target={Read(() => method.DeclaringType?.FullName)}::{Read(method.ToString)}"
            + $" reflectedType={Read(() => method.ReflectedType?.FullName)}"
            + $" module={Read(() => method.Module.ScopeName)} mvid={Read(() => method.Module.ModuleVersionId.ToString())}"
            + $" token={Read(() => $"0x{method.MetadataToken:X8}")}"
            + $" sameObject={ReferenceEquals(method, getter)}"
            + $" sameModule={Read(() => ReferenceEquals(method.Module, getter.Module).ToString())}"
            + $" sameHandle={Read(() => (method.MethodHandle.Value == getter.MethodHandle.Value).ToString())}"
            + $" sameDeclaringType={Read(() => ReferenceEquals(method.DeclaringType, getter.DeclaringType).ToString())}"
            + $" sameReflectedType={Read(() => ReferenceEquals(method.ReflectedType, getter.ReflectedType).ToString())}";
    }

    // 动态方法等操作数可能不提供令牌或句柄。逐项保留未知原因，继续输出其余证据和原有异常。
    private static string Read(Func<string> read)
    {
        try { return read() ?? "null"; }
        catch (Exception exception) { return $"unknown({exception.GetType().Name})"; }
    }
}
