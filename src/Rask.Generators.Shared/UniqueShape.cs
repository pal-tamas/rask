using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     A unique value (Rask.Values): a value object saying <c>Unique&lt;…&gt;</c> of itself — what its type arguments make of
///     the index's key, and the rows its <c>UniqueWhen&lt;TEntity&gt;.When</c> keeps.
/// </summary>
internal static partial class UniqueShape
{
    private static bool IsRaskValues(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal);
}
