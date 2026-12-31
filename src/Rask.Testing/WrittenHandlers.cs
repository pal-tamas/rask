using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using Rask.Core;

namespace Rask.Testing;

/// <summary>
///     Every handler an assembly's code hands to a component, whether or not a test ever drew it: read out of its compiled methods, so the app carries no list of
///     its own. A handler is a lambda or a method of the app's that returns nothing or a task, given to a step or a method that answers with a component.
/// </summary>
internal static class WrittenHandlers
{
    // What the call takes after the delegate is worked out in between, `.Remove(() => Erase(row), row.Name ?? …)`: no further than this.
    private const int NearBy = 80;

    private static readonly FrozenDictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToFrozenDictionary(static code => code.Value);

    private static readonly ConcurrentDictionary<Assembly, IReadOnlySet<MethodInfo>> Known = new();

    internal static IReadOnlySet<MethodInfo> In(Assembly app) => Known.GetOrAdd(app, Written);

    private static IReadOnlySet<MethodInfo> Written(Assembly app) =>
        TypesOf(app)
            .SelectMany(static type => type.GetTypeInfo().DeclaredMethods.Cast<MethodBase>().Concat(type.GetTypeInfo().DeclaredConstructors))
            .SelectMany(HandedBy)
            .Where(handler => handler.Module.Assembly == app)
            .ToHashSet();

    internal static IEnumerable<MethodInfo> MethodsOf(Assembly app) => TypesOf(app).SelectMany(static type => type.GetTypeInfo().DeclaredMethods);

    private static IEnumerable<Type> TypesOf(Assembly app)
    {
        try
        {
            return app.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            return partly.Types.OfType<Type>();
        }
    }

    private static IEnumerable<MethodInfo> HandedBy(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } body)
        {
            yield break;
        }

        var steps = Read(body);
        for (var at = 0; at + 1 < steps.Count; at++)
        {
            // ldftn M, newobj Action..ctor: a delegate over M.
            if ((steps[at].Code == OpCodes.Ldftn || steps[at].Code == OpCodes.Ldvirtftn)
                && steps[at + 1].Code == OpCodes.Newobj
                && Called(method, steps[at].Token) is MethodInfo { ReturnType: var returned } handler
                && (returned == typeof(void) || returned == typeof(Task) || returned == typeof(ValueTask))
                && Called(method, steps[at + 1].Token)?.DeclaringType is { } made
                && Taker(method, steps, at + 2, made) is { } taker
                && Draws(taker))
            {
                yield return handler;
            }
        }
    }

    // The first call after it that takes a delegate of its type.
    private static MethodBase? Taker(MethodBase method, List<(OpCode Code, int Token)> steps, int from, Type made)
    {
        for (var at = from; at < Math.Min(steps.Count, from + NearBy); at++)
        {
            if (steps[at].Code.FlowControl == FlowControl.Call
                && Called(method, steps[at].Token) is { } called
                && called.GetParameters().Any(parameter => Same(parameter.ParameterType, made)))
            {
                return called;
            }
        }

        return null;
    }

    private static bool Same(Type parameter, Type made) =>
        parameter == made || (parameter.IsGenericType && made.IsGenericType && parameter.GetGenericTypeDefinition() == made.GetGenericTypeDefinition());

    // A callback of a component's, or a step or method that answers with a component.
    private static bool Draws(MethodBase taker) =>
        taker is MethodInfo { ReturnType: var answered }
            ? IsComponent(answered) || taker.DeclaringType?.Name.StartsWith("RaskSeed_", StringComparison.Ordinal) is true
            : taker.DeclaringType is { } made
              && (made == typeof(Callback) || (made.IsGenericType && (made.GetGenericTypeDefinition() == typeof(Callback<>) || made.GetGenericTypeDefinition() == typeof(Callback<,>))));

    private static bool IsComponent(Type answered) =>
        answered.IsGenericParameter ? answered.GetGenericParameterConstraints().Any(IsComponent) : typeof(Component).IsAssignableFrom(answered);

    [SuppressMessage("Design", "CA1031", Justification = "A call into an assembly the test project does not carry is no handler of the app's.")]
    private static MethodBase? Called(MethodBase method, int token)
    {
        try
        {
            return method.Module.ResolveMethod(
                token,
                method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null,
                method.IsGenericMethod ? method.GetGenericArguments() : null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static List<(OpCode Code, int Token)> Read(byte[] body)
    {
        var steps = new List<(OpCode, int)>();
        for (var at = 0; at < body.Length;)
        {
            var code = Codes[body[at] == 0xFE ? (short)(0xFE00 | body[at + 1]) : body[at]];
            at += code.Size;
            steps.Add((code, code.OperandType is OperandType.InlineMethod ? BitConverter.ToInt32(body, at) : 0));
            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(body, at)),
                _ => 4,
            };
        }

        return steps;
    }
}
