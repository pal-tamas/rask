using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     Reads the value objects an entity's static <c>Configure</c> keeps whole in one JSON column —
///     <c>b.Json(t =&gt; t.Settings)</c> — from its source, so the read face shows that column as the value object.
/// </summary>
/// <remarks>
///     Only a call bound to Rask.Data's <c>Json</c> whose member is a property of the entity. Like
///     <see cref="ConfiguredRelationships" />, it sees what is written in that method — not a helper it calls.
/// </remarks>
internal static class ConfiguredJson
{
    private const string JsonExtensions = "Rask.Data.JsonBuilderExtensions";

    /// <summary>The names of the properties <paramref name="entity" />'s <c>Configure</c> keeps as JSON.</summary>
    public static IReadOnlyList<string> Of(INamedTypeSymbol entity, Compilation compilation, CancellationToken cancellationToken)
    {
        var found = new List<string>();

        foreach (var reference in entity.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences))
        {
            var syntax = reference.GetSyntax(cancellationToken);
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);

            foreach (var call in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call is { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Json" }, ArgumentList.Arguments.Count: >= 1 } &&
                    Read(call, model, cancellationToken) is { } property)
                {
                    found.Add(property);
                }
            }
        }

        return found;
    }

    // b.Json(t => t.Settings, …): the property's value object is one JSON column.
    private static string? Read(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol method &&
        string.Equals((method.ReducedFrom ?? method).ContainingType.ToDisplayString(), JsonExtensions, StringComparison.Ordinal) &&
        call.ArgumentList.Arguments[0].Expression is SimpleLambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax access }
            ? access.Name.Identifier.ValueText
            : null;
}
