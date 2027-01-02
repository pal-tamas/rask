using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>Which lists of an aggregate Rask.Data keeps: its own parts, and its references to others.</summary>
internal static class HasManyShape
{
    /// <summary>Whether <paramref name="type" /> is a list of an aggregate's own parts: <c>HasMany&lt;X&gt;</c> or <c>HasOneOrMany&lt;X&gt;</c>.</summary>
    public static bool Is(ITypeSymbol? type) => IsList(type, "HasMany", "HasOneOrMany");

    /// <summary>Whether only the aggregate that declares <paramref name="type" /> changes it: its parts, or its references (<c>BelongsToMany&lt;X&gt;</c>).</summary>
    public static bool IsHeld(ITypeSymbol? type) => Is(type) || IsList(type, "BelongsToMany", "BelongsToOneOrMany");

    /// <summary>Whether <paramref name="type" /> is a list no save leaves empty: <c>HasOneOrMany&lt;X&gt;</c> or <c>BelongsToOneOrMany&lt;X&gt;</c>.</summary>
    public static bool HoldsOne(ITypeSymbol? type) => IsList(type, "HasOneOrMany", "BelongsToOneOrMany");

    private static bool IsList(ITypeSymbol? type, string one, string other) =>
        type is INamedTypeSymbol { Arity: 1 } named &&
        (string.Equals(named.Name, one, StringComparison.Ordinal) || string.Equals(named.Name, other, StringComparison.Ordinal)) &&
        named.ContainingNamespace is { Name: "Data", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } };
}
