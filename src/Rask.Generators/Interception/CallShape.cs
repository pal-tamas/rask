using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators.Interception;

/// <summary>
///     What an interceptor written around a call needs to know of the method it reaches — and why one cannot be
///     written. Shared by every generator that holds a call to a marked method where it is written
///     (<c>[Authorize]</c>, <c>[Uninterruptible]</c>).
/// </summary>
internal static class CallShape
{
    /// <summary>How a signature names a type: from the root, nullability included.</summary>
    public static readonly SymbolDisplayFormat Signature = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>The method as a person reads it, with its parameters' types: <c>App.Page.Remove(int)</c>.</summary>
    public static string Named(IMethodSymbol method) =>
        method.ContainingType.ToDisplayString() + "." + method.Name
        + "(" + string.Join(", ", method.Parameters.Select(p => p.Type.ToDisplayString())) + ")";

    /// <summary>The method's type, as the interceptor's signature names it.</summary>
    public static string ContainingType(IMethodSymbol method) => method.ContainingType.ToDisplayString(Signature);

    /// <summary>What the method hands back, as the interceptor's signature names it.</summary>
    public static string ReturnType(IMethodSymbol method, Compilation compilation) =>
        method.ReturnsVoid ? "void" : GeneratedModelShape.DisplayName(method.ReturnType, Signature, compilation);

    /// <summary>The <c>[InterceptsLocation]</c> naming <paramref name="call" />, or null when the compiler gives it none.</summary>
    public static string? Intercepts(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellation)
    {
#pragma warning disable RSEXPERIMENTAL002 // the interceptable-location API is the documented way to name a call to intercept
        return model.GetInterceptableLocation(call, cancellation)?.GetInterceptsLocationAttributeSyntax();
#pragma warning restore RSEXPERIMENTAL002
    }

    /// <summary>
    ///     Why <paramref name="call" /> cannot be intercepted where it is written — said as the end of a sentence
    ///     (<c>it is generic</c>) — or null when it can.
    /// </summary>
    public static string? Unsupported(
        InvocationExpressionSyntax call, IMethodSymbol method, SemanticModel model, CancellationToken cancellation)
    {
        if (method.IsGenericMethod || method.ContainingType.IsGenericType)
        {
            return "it is generic";
        }

        if (method.ReturnsByRef || method.ReturnsByRefReadonly)
        {
            return "it returns by reference";
        }

        if (call.Expression is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax })
        {
            return "it is called through base";
        }

        var assembly = model.Compilation.Assembly;
        if (!Reachable(method.ContainingType, assembly) || (!method.ReturnsVoid && !Reachable(method.ReturnType, assembly))
            || method.Parameters.Any(p => !Reachable(p.Type, assembly)))
        {
            return "its type or a type in its signature is private";
        }

        return InExpressionTree(call, model, cancellation) ? "it is called inside an expression tree" : null;
    }

    /// <summary>
    ///     A type another generator makes is unseen here and prints as the bare name its author wrote. A Rask model or
    ///     read face is named from the root; any other is named inside the method's own lookup, rebuilt — or, when that
    ///     cannot be rebuilt exactly, <paramref name="unsupported" /> says so and the call is left unintercepted rather
    ///     than written uncompilable.
    /// </summary>
    public static EquatableArray<string>? Scope(
        IMethodSymbol method, Compilation compilation, CancellationToken cancellation, out string? unsupported)
    {
        unsupported = null;
        var signature = method.Parameters.Select(p => (Type: p.Type, TypeOf: true))
            .Append((Type: method.ReturnType, TypeOf: false))
            .ToList();
        if (!signature.Any(t => DeclarationScope.NamesUnseen(t.Type, compilation)))
        {
            return null;
        }

        var scope = signature.All(t => DeclarationScope.Nameable(t.Type, compilation, t.TypeOf))
                    && method.DeclaringSyntaxReferences.FirstOrDefault() is { } declaration
            ? DeclarationScope.Of(declaration.GetSyntax(cancellation), compilation, cancellation)
            : null;
        if (scope is null)
        {
            unsupported = "a type in its signature is made by another generator and cannot be named from generated code";
        }

        return scope;
    }

    /// <summary>What the method hands back: nothing, a value, or a task the interceptor can wait for.</summary>
    public static InterceptedReturn Returns(IMethodSymbol method)
    {
        if (method.ReturnsVoid)
        {
            return InterceptedReturn.Void;
        }

        var returned = method.ReturnType.OriginalDefinition.ToDisplayString();
        return returned switch
        {
            "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task<TResult>" => InterceptedReturn.Task,
            "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask<TResult>" => InterceptedReturn.ValueTask,
            _ => InterceptedReturn.Value,
        };
    }

    /// <summary>Whether the interceptor may wait for the task: only where an async method may — no ref, out or in parameter, no ref struct.</summary>
    public static bool Awaits(IMethodSymbol method) =>
        Returns(method) is InterceptedReturn.Task or InterceptedReturn.ValueTask
        && method.Parameters.All(p => p.RefKind == RefKind.None && !p.Type.IsRefLikeType);

    /// <summary>One parameter, as the interceptor and its accessor repeat it.</summary>
    public static InterceptedParameter Parameter(IParameterSymbol parameter, Compilation compilation)
    {
        var modifier = parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In => "in ",
            RefKind.RefReadOnlyParameter => "ref readonly ",
            _ => parameter.IsParams ? "params " : string.Empty,
        };
        var typeOf = "typeof(" + GeneratedModelShape.DisplayName(parameter.Type, SymbolDisplayFormat.FullyQualifiedFormat, compilation)
                     + ")" + (parameter.RefKind == RefKind.None ? string.Empty : ".MakeByRefType()");
        return new InterceptedParameter(
            GeneratedModelShape.DisplayName(parameter.Type, Signature, compilation), typeOf, modifier, "@" + parameter.Name);
    }

    /// <summary>Whether <paramref name="type" /> carries an attribute named <paramref name="name" /> in <paramref name="ns" />.</summary>
    public static bool Is(INamedTypeSymbol? type, string ns, string name) =>
        type is not null && string.Equals(type.Name, name, StringComparison.Ordinal)
        && string.Equals(type.ContainingNamespace.ToDisplayString(), ns, StringComparison.Ordinal);

    // Whether a file-local class in this assembly can name the type: the interceptor repeats the signature.
    private static bool Reachable(ITypeSymbol type, IAssemblySymbol assembly)
    {
        for (ISymbol? at = type; at is INamedTypeSymbol named; at = named.ContainingType)
        {
            if (named.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return false;
            }

            if (named.DeclaredAccessibility == Accessibility.Internal
                && !assembly.Equals(named.ContainingAssembly, SymbolEqualityComparer.Default)
                && !named.ContainingAssembly.GivesAccessTo(assembly))
            {
                return false;
            }

            if (named.TypeArguments.Any(t => !Reachable(t, assembly)))
            {
                return false;
            }
        }

        return type is not IArrayTypeSymbol array || Reachable(array.ElementType, assembly);
    }

    private static bool InExpressionTree(SyntaxNode call, SemanticModel model, CancellationToken cancellation) =>
        call.Ancestors().OfType<LambdaExpressionSyntax>()
            .Any(lambda => model.GetTypeInfo(lambda, cancellation).ConvertedType is INamedTypeSymbol
            {
                Name: "Expression", ContainingNamespace: { } ns,
            } && string.Equals(ns.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal));
}
