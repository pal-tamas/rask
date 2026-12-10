using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What a <c>public HasOne&lt;Content&gt; Content { get; }</c> or a <c>public BelongsToThrough&lt;Tank, TankPistol&gt; Tank { get; }</c>
///     declares: the one row of another entity that belongs to this one — never a column, a form's field or anything a save
///     writes.
/// </summary>
internal static class HasOneShape
{
    /// <summary>
    ///     The entity <paramref name="type" /> reads and the link it reads it through — <c>(Tank, TankPistol)</c> of
    ///     <c>BelongsToThrough&lt;Tank, TankPistol&gt;</c>, <c>(Content, null)</c> of <c>HasOne&lt;Content&gt;</c> — or null for
    ///     another type.
    /// </summary>
    public static (INamedTypeSymbol Target, INamedTypeSymbol? Via)? Of(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { Name: "HasOne" or "BelongsToThrough" } named ||
            !string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
        {
            return null;
        }

        var arguments = named.TypeArguments;
        return named.Name switch
        {
            "HasOne" when arguments.Length == 1 && arguments[0] is INamedTypeSymbol target => (target, null),
            "BelongsToThrough" when arguments.Length == 2 && arguments[0] is INamedTypeSymbol target &&
                                    arguments[1] is INamedTypeSymbol via => (target, via),
            _ => null,
        };
    }

    /// <summary>Whether <paramref name="property" /> is a <c>HasOne</c> or <c>BelongsToThrough</c>: never stored, read on the read face alone.</summary>
    public static bool Is(IPropertySymbol property) => !property.IsStatic && Of(property.Type) is not null;
}
