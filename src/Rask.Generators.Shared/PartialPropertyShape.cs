using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     The half of a property Rask completes — <c>public partial BelongsTo&lt;Vehicle&gt;? Vehicle { get; }</c>,
///     <c>public partial HasMany&lt;Chip&gt; Chips { get; }</c> — and what keeps a generator from adding the other half.
/// </summary>
internal static class PartialPropertyShape
{
    /// <summary>Whether <paramref name="declaration" /> is <c>partial … { get; }</c>: no setter, no body, no initializer.</summary>
    public static bool IsPartialGetOnly(PropertyDeclarationSyntax declaration) =>
        declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
        declaration is { ExpressionBody: null, Initializer: null, AccessorList.Accessors.Count: 1 } &&
        declaration.AccessorList.Accessors[0] is { Body: null, ExpressionBody: null } get &&
        get.Keyword.IsKind(SyntaxKind.GetKeyword);

    /// <summary>
    ///     <paramref name="type" /> and each type it is nested in that is not declared <c>partial</c>, innermost first:
    ///     the types a generated half cannot join.
    /// </summary>
    public static IEnumerable<INamedTypeSymbol> NotPartial(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (!current.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is TypeDeclarationSyntax t && t.Modifiers.Any(SyntaxKind.PartialKeyword)))
            {
                yield return current;
            }
        }
    }
}
