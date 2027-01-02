using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Rask.Core;

/// <summary>
///     The captured values a lambda actually reads: the closure fields its body loads, and those the compiler-made
///     methods it calls load (a local function, a nested lambda's closure, an async lambda's state machine).
/// </summary>
/// <remarks>
///     <para>
///         One closure object holds every variable captured in one scope, so <c>() =&gt; _open = true</c> written in a
///         render beside <c>() =&gt; Remove(row)</c> shares a closure with <c>row</c> and is made again with every new
///         <c>row</c> — though it never reads it. Two handlers are the same when what they READ is the same
///         (<see cref="HandlerSameness" />): a value in the closure the body never touches says nothing about which
///         handler this is, and comparing it judged a press on a page that renders on its own stale.
///     </para>
///     <para>
///         Read from the method's IL. Where the body cannot be read (a runtime without IL, a token that will not
///         resolve) the answer is <c>null</c> and every captured value counts, as before: the safe answer.
///     </para>
/// </remarks>
internal static class HandlerReads
{
    // How deep the calls into compiler-made methods are followed: a local function calling another, a lambda in one.
    private const int MaxDepth = 4;

    private static readonly ConcurrentDictionary<MethodInfo, HashSet<FieldInfo>?> Reads = new();

    private static readonly Dictionary<short, OpCode> OpCodesByValue = BuildOpCodes();

    /// <summary>
    ///     The closure fields <paramref name="method" /> reads, or <c>null</c> when that cannot be told. Read once per
    ///     method and shared: never written to.
    /// </summary>
    internal static HashSet<FieldInfo>? Of(MethodInfo method) => Reads.GetOrAdd(method, static m => Collect(m));

    private static HashSet<FieldInfo>? Collect(MethodInfo method)
    {
        var fields = new HashSet<FieldInfo>();
        return Walk(method, fields, new HashSet<MethodBase>(), 0) ? fields : null;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the body of a compiler-made closure method the handler runs. Trimming keeps a body it " +
            "runs, and reading it only narrows which captured values are compared; no body makes the answer null.")]
    private static bool Walk(MethodBase method, HashSet<FieldInfo> fields, HashSet<MethodBase> seen, int depth)
    {
        if (!seen.Add(method))
        {
            return true;
        }

        byte[]? il;
        try
        {
            il = method.GetMethodBody()?.GetILAsByteArray();
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or MemberAccessException)
        {
            return false;
        }

        if (il is null)
        {
            return false;
        }

        var context = new Body(method.Module, method.DeclaringType is { IsGenericType: true } owner ? owner.GetGenericArguments() : null,
            method.IsGenericMethod ? method.GetGenericArguments() : null);
        var at = 0;
        while (at < il.Length)
        {
            short value = il[at++];
            if (value == 0xFE && at < il.Length)
            {
                value = (short)(0xFE00 | il[at++]);
            }

            if (!OpCodesByValue.TryGetValue(value, out var code))
            {
                return false;
            }

            var operand = OperandSize(code.OperandType, il, at);
            if (operand < 0 || at + operand > il.Length || (operand == 4 && !Visit(code, BitConverter.ToInt32(il, at), context, fields, seen, depth)))
            {
                return false;
            }

            at += operand;
        }

        return true;
    }

    private readonly record struct Body(Module Module, Type[]? TypeArguments, Type[]? MethodArguments);

    // One instruction: a closure field loaded is read; a compiler-made method called is walked too. False when the
    // answer cannot be told.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Resolves the tokens of a compiler-made closure method's own body. A token that no longer " +
            "resolves makes the answer null, and every captured value is compared, as without this.")]
    private static bool Visit(OpCode code, int token, Body body, HashSet<FieldInfo> fields, HashSet<MethodBase> seen, int depth)
    {
        try
        {
            // An async lambda's own method only starts its state machine, which holds the closure and runs the body: the
            // body is where the captured values are read. Taken for the whole of it, the method read nothing, and two
            // async deletes over two rows were one handler.
            if (code == OpCodes.Stfld
                && body.Module.ResolveField(token, body.TypeArguments, body.MethodArguments)?.DeclaringType is { } machine
                && typeof(IAsyncStateMachine).IsAssignableFrom(machine))
            {
                return BodyOf(machine) is { } moveNext && Walk(moveNext, fields, seen, depth);
            }

            if (code.OperandType == OperandType.InlineField && (code == OpCodes.Ldfld || code == OpCodes.Ldflda))
            {
                if (body.Module.ResolveField(token, body.TypeArguments, body.MethodArguments) is { DeclaringType: { } holder } field
                    && DelegateOwner.IsDisplayClass(holder))
                {
                    fields.Add(field);
                }

                return true;
            }

            if (code.OperandType == OperandType.InlineMethod && (code == OpCodes.Call || code == OpCodes.Callvirt || code == OpCodes.Ldftn)
                && body.Module.ResolveMethod(token, body.TypeArguments, body.MethodArguments) is { } called
                && IsCompilerMade(called))
            {
                return depth < MaxDepth && Walk(called, fields, seen, depth + 1);
            }

            return true;
        }
        catch (Exception e) when (e is ArgumentException or BadImageFormatException or MissingMemberException
                                      or NotSupportedException or TypeLoadException)
        {
            return false;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "The state machine's MoveNext runs the handler, so trimming keeps it; without it the answer is " +
            "null, and every captured value is compared.")]
#pragma warning disable S3011 // the compiler's own method, private on the type it makes: reading its body is the comparison
    private static MethodInfo? BodyOf(Type machine) =>
        machine.GetMethod(nameof(IAsyncStateMachine.MoveNext), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
#pragma warning restore S3011

    // A local function or a lambda's body: a method the compiler named, or one on a closure type.
    private static bool IsCompilerMade(MethodBase method) =>
        method.Name.StartsWith('<')
        || (method.DeclaringType is { } type && DelegateOwner.IsDisplayClass(type));

    private static int OperandSize(OperandType type, byte[] il, int at) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => at + 4 <= il.Length ? 4 + (4 * BitConverter.ToInt32(il, at)) : -1,
        _ => 4,
    };

    private static Dictionary<short, OpCode> BuildOpCodes()
    {
        var codes = new Dictionary<short, OpCode>();
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode code)
            {
                codes[code.Value] = code;
            }
        }

        return codes;
    }
}
