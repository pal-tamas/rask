using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Interception;
using Rask.Generators.Shared;

namespace Rask.Generators.Authorization;

/// <summary>Finds the calls to a component method that carries <c>[Authorize]</c>.</summary>
internal static class GuardedCalls
{
    /// <summary>The call <paramref name="context" /> holds when it reaches a guarded component method; null otherwise.</summary>
    public static GuardedCall? Of(GeneratorSyntaxContext context, CancellationToken cancellation)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(call, cancellation).Symbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method
            || !Intercepted(method))
        {
            return null;
        }

        var compilation = context.SemanticModel.Compilation;
        var unsupported = CallShape.Unsupported(call, method, context.SemanticModel, cancellation);
        var scope = unsupported is null ? CallShape.Scope(method, compilation, cancellation, out unsupported) : null;
        var intercepts = unsupported is null ? CallShape.Intercepts(call, context.SemanticModel, cancellation) : null;
        var line = call.GetLocation().GetLineSpan();
        return new GuardedCall(
            intercepts,
            CallShape.Named(method),
            CallShape.ContainingType(method),
            method.Name,
            CallShape.ReturnType(method, compilation),
            CallShape.Returns(method),
            CallShape.Awaits(method),
            method.IsStatic,
            new EquatableArray<InterceptedParameter>(method.Parameters.Select(p => CallShape.Parameter(p, compilation))),
            unsupported ?? (intercepts is null ? "the compiler gives this call no location to intercept" : null),
            scope,
            line.Path,
            call.Span,
            line.Span);
    }

    /// <summary>Whether a call to <paramref name="method" /> is intercepted to check the person: a component method with <c>[Authorize]</c>.</summary>
    public static bool Intercepted(IMethodSymbol method) => Guarded(method) && IsComponent(method.ContainingType);

    // Any [Authorize] — or an attribute of the app's own that is one — and no [AllowAnonymous] beside it.
    private static bool Guarded(IMethodSymbol method)
    {
        var guarded = false;
        foreach (var attribute in method.GetAttributes())
        {
            if (attribute.AttributeClass is not { } type)
            {
                continue;
            }

            if (Implements(type, "IAllowAnonymous"))
            {
                return false;
            }

            guarded |= Implements(type, "IAuthorizeData");
        }

        return guarded;
    }

    private static bool Implements(INamedTypeSymbol type, string name) =>
        type.AllInterfaces.Any(i => CallShape.Is(i, "Microsoft.AspNetCore.Authorization", name));

    private static bool IsComponent(INamedTypeSymbol? type)
    {
        for (var at = type; at is not null; at = at.BaseType)
        {
            if (CallShape.Is(at, "Rask.Core", "Component"))
            {
                return true;
            }
        }

        return false;
    }
}
