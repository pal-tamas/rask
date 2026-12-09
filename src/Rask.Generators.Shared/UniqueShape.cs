using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     A <c>Unique&lt;T, …&gt;</c> property (Rask.Values): the value it wraps — what a form, a read face and a generated entry
///     hold in its place — and what its other type arguments make of the index's key.
/// </summary>
internal static partial class UniqueShape
{
    /// <summary>
    ///     The <c>Unique&lt;…&gt;</c> type <paramref name="type" /> is, or derives from as a value object of its own
    ///     (<c>record VehiclePlate : Unique&lt;PlateNumber, Tenant&gt;</c>), nullable aside; or null.
    /// </summary>
    public static INamedTypeSymbol? Of(ITypeSymbol? type)
    {
        for (var current = type?.WithNullableAnnotation(NullableAnnotation.NotAnnotated) as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Unique", IsGenericType: true, TypeArguments.Length: >= 1 and <= 5, ContainingType: null } &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>A value object deriving from <c>Unique&lt;…&gt;</c>, or null for the wrapper itself and any other type.</summary>
    public static INamedTypeSymbol? DerivedOf(ITypeSymbol? type) =>
        type?.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named && Of(named) is { } unique &&
        !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, unique.OriginalDefinition)
            ? named
            : null;

    /// <summary>Whether <paramref name="type" /> is a <c>Unique&lt;…&gt;</c>.</summary>
    public static bool Is(ITypeSymbol? type) => Of(type) is not null;

    /// <summary>
    ///     The value a <c>Unique&lt;T, …&gt;</c> wraps, annotated as the property is — <c>DriverName</c> of
    ///     <c>Unique&lt;DriverName&gt;</c>, <c>CardNumber?</c> of <c>Unique&lt;CardNumber&gt;?</c> — or <paramref name="type" />
    ///     itself for any other type.
    /// </summary>
    public static ITypeSymbol ValueOrSelf(ITypeSymbol type)
    {
        if (Of(type) is not { } unique)
        {
            return type;
        }

        var value = unique.TypeArguments[0];
        var optional = type.NullableAnnotation == NullableAnnotation.Annotated && value.IsReferenceType;
        return value.WithNullableAnnotation(optional ? NullableAnnotation.Annotated : NullableAnnotation.NotAnnotated);
    }

    /// <summary>The entity a <c>UniqueWhen&lt;TAggregate&gt;</c> condition is over, or null for a type that is none.</summary>
    public static INamedTypeSymbol? ConditionOf(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "UniqueWhen", TypeArguments.Length: 1 } &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal))
            {
                return current.TypeArguments[0] as INamedTypeSymbol;
            }
        }

        return null;
    }
}
