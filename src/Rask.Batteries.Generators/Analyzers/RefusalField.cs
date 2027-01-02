using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The lambda a throw site writes for a field a refusal names: <c>LastDay</c> is <c>() =&gt; lastDay</c> where the step
///     takes a <c>lastDay</c>, or <c>() =&gt; LastDay</c> inside the aggregate — read back as Rask's <c>FieldPath</c> reads
///     it at run time (a local or a parameter capitalised, a member by its name, <c>this</c> left out).
/// </summary>
internal static class RefusalField
{
    /// <summary>Whether <paramref name="field" /> is a chain of plain names, <c>Kind.SumInvoice</c>.</summary>
    public static bool IsPath(string field) =>
        field.Length > 0 && field.Split('.').All(static name => SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None);

    /// <summary>Whether <paramref name="statement" /> calls Rask's <c>RefusedWhen.When</c> where <paramref name="position" /> is.</summary>
    public static bool Binds(SemanticModel model, int position, string statement, CancellationToken cancellationToken) =>
        Call(model, position, statement, cancellationToken) is not null;

    /// <summary>
    ///     The lambda body at <paramref name="position" /> that names <paramref name="field" />, a parameter or local first,
    ///     else a member; null when none there does.
    /// </summary>
    public static string? Written(SemanticModel model, int position, string field, CancellationToken cancellationToken)
    {
        var names = field.Split('.');
        // Asked of the model itself: a speculative one does not answer GetEnclosingSymbol for the original tree.
        var inStruct = model.GetEnclosingSymbol(position, cancellationToken)?.ContainingType is { TypeKind: TypeKind.Struct };
        foreach (var head in Heads(names[0]))
        {
            var body = string.Join(".", new[] { head }.Concat(names.Skip(1)));
            if (Call(model, position, "UnprocessableContent.When(true, () => " + body + ", \"\");", cancellationToken) is not { } bound ||
                bound.Call.ArgumentList.Arguments[1].Expression is not ParenthesizedLambdaExpressionSyntax { ExpressionBody: { } named })
            {
                continue;
            }

            if (string.Equals(PathOf(named, bound.Speculative, position, inStruct, cancellationToken), field, System.StringComparison.Ordinal))
            {
                return body;
            }
        }

        return null;
    }

    // `lastDay` before `LastDay`: the step's own input reads plainer than the member it is about to set.
    private static IEnumerable<string> Heads(string name)
    {
        var lower = char.ToLowerInvariant(name[0]) + name.Substring(1);
        if (!string.Equals(lower, name, System.StringComparison.Ordinal) &&
            SyntaxFacts.GetKeywordKind(lower) == SyntaxKind.None &&
            SyntaxFacts.GetContextualKeywordKind(lower) == SyntaxKind.None)
        {
            yield return lower;
        }

        yield return name;
    }

    private static (InvocationExpressionSyntax Call, SemanticModel Speculative)? Call(
        SemanticModel model, int position, string text, CancellationToken cancellationToken)
    {
        var statement = SyntaxFactory.ParseStatement(text);
        if (statement.ContainsDiagnostics ||
            statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } ||
            !model.TryGetSpeculativeSemanticModel(position, statement, out var speculative) ||
            speculative.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol { Name: "When" } method ||
            !IsRefusedWhen(method.ContainingType))
        {
            return null;
        }

        return (call, speculative);
    }

    // A member of an extension block is held by the block, which the static class holds: either is RefusedWhen's.
    private static bool IsRefusedWhen(INamedTypeSymbol? type)
    {
        for (var at = type; at is not null; at = at.ContainingType)
        {
            if (at is { Name: "RefusedWhen", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } })
            {
                return true;
            }
        }

        return false;
    }

    // The path Rask's FieldPath reads off the lambda at run time, or null for a chain it would not read as one.
    private static string? PathOf(ExpressionSyntax body, SemanticModel model, int position, bool inStruct, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        var node = body;
        while (node is MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access)
        {
            if (model.GetSymbolInfo(access, cancellationToken).Symbol is not (IPropertySymbol { IsStatic: false, IsIndexer: false } or IFieldSymbol { IsStatic: false, IsConst: false }) ||
                access.Name is not IdentifierNameSyntax)
            {
                return null;
            }

            names.Add(access.Name.Identifier.ValueText);
            node = access.Expression;
        }

        if (node is not IdentifierNameSyntax head || Head(model.GetSymbolInfo(head, cancellationToken).Symbol, position, inStruct) is not { } first)
        {
            return null;
        }

        names.Add(first);
        names.Reverse();
        return string.Join(".", names);
    }

    // The first name: a local or a parameter is captured and capitalised, a member of `this` (or a static one) kept as
    // it is. A struct's `this`, a ref, a ref struct or a local declared later cannot be captured, so none is a field.
    private static string? Head(ISymbol? symbol, int position, bool inStruct) => symbol switch
    {
        ILocalSymbol { IsConst: false, IsRef: false } local when !local.Type.IsRefLikeType && DeclaredBefore(local, position) => FormName(local.Name),
        IParameterSymbol { RefKind: RefKind.None } parameter when !parameter.Type.IsRefLikeType => FormName(parameter.Name),
        IPropertySymbol { IsIndexer: false } property when property.IsStatic || !inStruct => property.Name,
        IFieldSymbol { IsConst: false } field when field.ContainingType.TypeKind != TypeKind.Enum && (field.IsStatic || !inStruct) => field.Name,
        _ => null,
    };

    private static bool DeclaredBefore(ILocalSymbol local, int position) =>
        local.DeclaringSyntaxReferences.Length > 0 && local.DeclaringSyntaxReferences[0].Span.Start < position;

    private static string FormName(string name) =>
        name.Length == 0 || char.IsUpper(name[0]) ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);
}
