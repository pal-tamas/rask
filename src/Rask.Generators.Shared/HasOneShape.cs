using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What a <c>public HasOne&lt;Content&gt; Content { get; }</c> or a <c>public HasOneThrough&lt;Tank, TankPistol&gt; Tank { get; }</c>
///     declares: the one row of another entity that belongs to this one — never a column, a form's field or anything a save
///     writes.
/// </summary>
internal static class HasOneShape
{
    /// <summary>
    ///     The entity <paramref name="type" /> reads and the link it reads it through — <c>(Tank, TankPistol)</c> of
    ///     <c>HasOneThrough&lt;Tank, TankPistol&gt;</c>, <c>(Content, null)</c> of <c>HasOne&lt;Content&gt;</c> — or null for
    ///     another type.
    /// </summary>
    public static (INamedTypeSymbol Target, INamedTypeSymbol? Via)? Of(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { Name: "HasOne" or "HasOneThrough" } named ||
            !string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
        {
            return null;
        }

        return named.TypeArguments switch
        {
            [INamedTypeSymbol target] when named.Name == "HasOne" => (target, null),
            [INamedTypeSymbol target, INamedTypeSymbol via] when named.Name == "HasOneThrough" => (target, via),
            _ => null,
        };
    }

    /// <summary>Whether <paramref name="property" /> is a <c>HasOne</c> or <c>HasOneThrough</c>: never stored, read on the read face alone.</summary>
    public static bool Is(IPropertySymbol property) => !property.IsStatic && Of(property.Type) is not null;
}
