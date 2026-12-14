using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>What an opener hands the base write: a draft the generator maps, or the aggregate built by hand.</summary>
internal enum OpenerKind
{
    /// <summary><c>Create&lt;X&gt;(draft)</c>, <c>Create&lt;X&gt;(draft, before)</c>, <c>base.Update(draft)</c>.</summary>
    Draft,

    /// <summary><c>Create&lt;X&gt;(() =&gt; …)</c>, <c>Create(async () =&gt; …)</c>.</summary>
    Build,
}

/// <summary>
///     One call of a protected base write in an aggregate, and the method it is made in — for a public one, the opener that
///     is the write's entry: <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>,
///     <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c>.
/// </summary>
/// <param name="Method">The method the call is made in.</param>
/// <param name="Kind">Whether it hands the base a draft or a build.</param>
/// <param name="Draft">The draft's static type, or null for a build — and for a call read without a semantic model.</param>
/// <param name="DefaultRequest">Whether the draft is the generated <c>CreateRequest</c> / <c>UpdateRequest</c>.</param>
/// <param name="Call">The base call, where a diagnostic about the draft points when its type is not the app's own.</param>
internal sealed record Opener(IMethodSymbol Method, OpenerKind Kind, ITypeSymbol? Draft, bool DefaultRequest, InvocationExpressionSyntax Call)
{
    /// <summary>Whether it writes onto a stored aggregate (<c>base.Update</c>) rather than building one.</summary>
    public bool Update => !Method.IsStatic && OpenerShape.IsBaseUpdate(Call);
}

/// <summary>
///     Recognises an aggregate's openers by the call they make: a static method that goes through the base
///     <c>Create</c> overloads, an instance method that calls <c>base.Update(draft)</c>.
/// </summary>
/// <remarks>
///     The semantic model is handed in, never made here: the generator hands its compilation's, an analyzer none — then the
///     calls are read off the syntax alone, which tells an opener from any other method but not the draft's type.
/// </remarks>
internal static class OpenerShape
{
    public const string CreateRequest = "CreateRequest";
    public const string UpdateRequest = "UpdateRequest";
    private const string CreateName = "Create";
    private const string UpdateName = "Update";

    /// <summary>
    ///     The create opener <paramref name="method" /> is — a static method of <paramref name="aggregate" /> whose body
    ///     calls the base <c>Create</c> — or null.
    /// </summary>
    public static Opener? CreateOpener(
        IMethodSymbol method, INamedTypeSymbol aggregate, Func<SyntaxTree, SemanticModel?> modelOf, CancellationToken cancellationToken) =>
        method is { IsStatic: true, MethodKind: MethodKind.Ordinary, IsGenericMethod: false } &&
        SymbolEqualityComparer.Default.Equals(method.ContainingType, aggregate)
            ? Calls(method, aggregate, modelOf, cancellationToken).FirstOrDefault(static c => !c.Update)
            : null;

    /// <summary>
    ///     The update opener <paramref name="method" /> is — a public instance method of <paramref name="aggregate" /> whose
    ///     body calls <c>base.Update(draft)</c> — or null.
    /// </summary>
    public static Opener? UpdateOpener(
        IMethodSymbol method, INamedTypeSymbol aggregate, Func<SyntaxTree, SemanticModel?> modelOf, CancellationToken cancellationToken) =>
        method is { IsStatic: false, MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public } &&
        SymbolEqualityComparer.Default.Equals(method.ContainingType, aggregate)
            ? Calls(method, aggregate, modelOf, cancellationToken).FirstOrDefault(static c => c.Update)
            : null;

    /// <summary>
    ///     Every call of the base <c>Create</c> or of <c>base.Update(draft)</c> that <paramref name="method" />'s body makes,
    ///     whatever the method — what the generator writes a mapping for, so no draft reaches the base unmapped.
    /// </summary>
    public static IEnumerable<Opener> Calls(
        IMethodSymbol method, INamedTypeSymbol aggregate, Func<SyntaxTree, SemanticModel?> modelOf, CancellationToken cancellationToken)
    {
        foreach (var reference in method.DeclaringSyntaxReferences)
        {
            var declaration = reference.GetSyntax(cancellationToken);
            var model = modelOf(declaration.SyntaxTree);
            foreach (var call in Body(declaration).SelectMany(static b => b.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()))
            {
                if (IsBaseUpdate(call) && !method.IsStatic)
                {
                    yield return Classify(method, aggregate, call, model, UpdateRequest, cancellationToken);
                }
                else if (IsBaseCreate(call, aggregate, model, cancellationToken))
                {
                    yield return Classify(method, aggregate, call, model, CreateRequest, cancellationToken);
                }
            }
        }
    }

    /// <summary>Whether <paramref name="call" /> is <c>base.Update(draft)</c>: the one call that writes a whole child list.</summary>
    public static bool IsBaseUpdate(InvocationExpressionSyntax call) =>
        call is
        {
            Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name.Identifier.ValueText: UpdateName },
            ArgumentList.Arguments.Count: 1,
        };

    /// <summary>
    ///     Whether <paramref name="type" /> is the generated default request of that name: nested in the aggregate, or not
    ///     yet written at all — the generator sees its own output as missing.
    /// </summary>
    public static bool IsDefaultRequest(ITypeSymbol? type, INamedTypeSymbol aggregate, string name) =>
        type is not null &&
        string.Equals(type.Name, name, StringComparison.Ordinal) &&
        (type.TypeKind == TypeKind.Error || SymbolEqualityComparer.Default.Equals(type.ContainingType, aggregate));

    // The base Create: `Create<X>(…)`, `base.Create(…)`, or `Create(() => …)` unqualified — resolved, or while a draft's type
    // is still missing only a candidate, to Rask.Data.Aggregate<TId>'s; one of the aggregate's own overloads is no base call.
    // With no model the syntax decides: a type argument, `base.`, or a build handed in.
    private static bool IsBaseCreate(InvocationExpressionSyntax call, INamedTypeSymbol aggregate, SemanticModel? model, CancellationToken cancellationToken)
    {
        var named = call.Expression switch
        {
            GenericNameSyntax generic => generic.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name: var name } => name.Identifier.ValueText,
            _ => null,
        };
        if (!string.Equals(named, CreateName, StringComparison.Ordinal) || call.ArgumentList.Arguments.Count == 0)
        {
            return false;
        }

        var bySyntax = call.Expression is GenericNameSyntax or MemberAccessExpressionSyntax ||
                       call.ArgumentList.Arguments[0].Expression is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax;
        if (model is null)
        {
            return bySyntax;
        }

        var info = model.GetSymbolInfo(call, cancellationToken);
        if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not { } target)
        {
            return bySyntax;
        }

        return target.ContainingType is { Name: "Aggregate", Arity: 1 } declaring &&
               !SymbolEqualityComparer.Default.Equals(declaring, aggregate) &&
               string.Equals(declaring.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
    }

    private static Opener Classify(
        IMethodSymbol method, INamedTypeSymbol aggregate, InvocationExpressionSyntax call, SemanticModel? model, string request, CancellationToken cancellationToken)
    {
        var first = call.ArgumentList.Arguments[0].Expression;
        if (first is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax)
        {
            return new Opener(method, OpenerKind.Build, null, false, call);
        }

        var type = model?.GetTypeInfo(first, cancellationToken).Type;
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Delegate })
        {
            return new Opener(method, OpenerKind.Build, null, false, call);
        }

        return new Opener(method, OpenerKind.Draft, type, IsDefaultRequest(type, aggregate, request), call);
    }

    private static SyntaxNode[] Body(SyntaxNode declaration) => declaration switch
    {
        BaseMethodDeclarationSyntax { ExpressionBody: { } arrow } => [arrow.Expression],
        BaseMethodDeclarationSyntax { Body: { } block } => [block],
        AccessorDeclarationSyntax { ExpressionBody: { } arrow } => [arrow.Expression],
        AccessorDeclarationSyntax { Body: { } block } => [block],
        ArrowExpressionClauseSyntax arrow => [arrow.Expression],
        _ => [],
    };
}
