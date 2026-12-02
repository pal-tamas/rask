using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Authorization;
using Rask.Generators.Interception;
using Rask.Generators.Shared;

namespace Rask.Generators.Shutdown;

/// <summary>Finds the calls to a method that carries <c>[Uninterruptible]</c>.</summary>
internal static class HeldCalls
{
    /// <summary>The call <paramref name="context" /> holds when it reaches a marked method; null otherwise.</summary>
    public static HeldCall? Of(GeneratorSyntaxContext context, CancellationToken cancellation)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(call, cancellation).Symbol is not IMethodSymbol method
            || !UninterruptibleDiagnostics.Marked(method))
        {
            return null;
        }

        var compilation = context.SemanticModel.Compilation;
        var direct = compilation.IsSymbolAccessibleWithin(method, compilation.Assembly);
        var unsupported = Kind(method) ?? CallShape.Unsupported(call, method, context.SemanticModel, cancellation) ?? Shape(method, direct);
        var scope = unsupported is null ? CallShape.Scope(method, compilation, cancellation, out unsupported) : null;
        var intercepts = unsupported is null ? CallShape.Intercepts(call, context.SemanticModel, cancellation) : null;
        var line = call.GetLocation().GetLineSpan();
        return new HeldCall(
            intercepts,
            CallShape.Named(method),
            UninterruptibleDiagnostics.ShortName(method),
            CallShape.ContainingType(method),
            method.Name,
            CallShape.ReturnType(method, compilation),
            CallShape.Returns(method),
            CallShape.Awaits(method),
            method.IsStatic,
            direct,
            new EquatableArray<InterceptedParameter>(method.Parameters.Select(p => CallShape.Parameter(p, compilation))),
            unsupported ?? (intercepts is null ? "the compiler gives this call no location to intercept" : null),
            scope,
            line.Path,
            call.Span,
            line.Span);
    }

    // An ordinary method, or a static one: an extension called as one, or a local function, has no interceptor shape here;
    // and a call the [Authorize] check already intercepts cannot take a second interceptor.
    private static string? Kind(IMethodSymbol method) => method.MethodKind switch
    {
        MethodKind.Ordinary when GuardedCalls.Intercepted(method) =>
            "its [Authorize] check intercepts it already — move the uninterruptible work into a method it calls",
        MethodKind.Ordinary => null,
        MethodKind.ReducedExtension => "it is an extension method — call it as a static method, or mark a method of the type",
        _ => "it is not an ordinary method",
    };

    // What the interceptor cannot wait for, or cannot reach.
    private static string? Shape(IMethodSymbol method, bool direct)
    {
        if (!method.IsStatic && method.ContainingType.IsValueType)
        {
            return "it is a method of a struct";
        }

        if (!direct && (method.IsVirtual || method.IsAbstract || method.IsOverride))
        {
            return "it is virtual and not reachable from generated code";
        }

        var returns = CallShape.Returns(method);
        if (returns is InterceptedReturn.Task or InterceptedReturn.ValueTask && !CallShape.Awaits(method))
        {
            return "it takes a ref, out or in parameter beside its task, so its end cannot be waited for";
        }

        return returns == InterceptedReturn.Value && Awaitable(method.ReturnType)
            ? "it hands back '" + method.ReturnType.ToDisplayString() + "', whose end a shutdown cannot see — return a Task or ValueTask"
            : null;
    }

    // Anything awaited or enumerated asynchronously runs on after the call returns.
    private static bool Awaitable(ITypeSymbol type) =>
        type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IAsyncEnumerable<T>"
        || type.GetMembers("GetAwaiter").OfType<IMethodSymbol>().Any(m => !m.IsStatic && m.Parameters.Length == 0)
        || type.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IAsyncEnumerable<T>");
}
