using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     An exclusive range (Rask.Values): a range value object that says <c>IExclusive&lt;…&gt;</c> of itself — what two rows
///     must share to conflict its marker's type arguments, the rows it is held among its <c>IExclusiveWhen&lt;TEntity&gt;.When</c>.
/// </summary>
internal static class ExclusiveShape
{
    /// <summary>What makes a property of <paramref name="type" /> exclusive, or null.</summary>
    public static UniqueUse? UseOf(ITypeSymbol type)
    {
        var value = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        if (value is not INamedTypeSymbol named || MarkerOf(named) is not { } marker)
        {
            return null;
        }

        return new UniqueUse(named, named, [.. marker.TypeArguments], Wrapped: false, When: WhenOf(named));
    }

    /// <summary>The <c>IExclusive</c> a range says of itself — the generic one when it says one — or null.</summary>
    public static INamedTypeSymbol? MarkerOf(INamedTypeSymbol type)
    {
        INamedTypeSymbol? found = null;
        foreach (var contract in type.AllInterfaces)
        {
            if (string.Equals(contract.Name, "IExclusive", StringComparison.Ordinal) && IsRaskValues(contract) &&
                (found is null || contract.Arity > found.Arity))
            {
                found = contract;
            }
        }

        return found;
    }

    /// <summary>The entity of the <c>IExclusiveWhen&lt;TEntity&gt;</c> <paramref name="type" /> says, or null.</summary>
    public static INamedTypeSymbol? WhenOf(INamedTypeSymbol type) =>
        type.AllInterfaces.FirstOrDefault(static i => i is { Name: "IExclusiveWhen", Arity: 1 } && IsRaskValues(i))?.TypeArguments[0] as INamedTypeSymbol;

    /// <summary>
    ///     What a type argument makes of the key: the tenant, an aggregate the row names, or — any other type — the one
    ///     property of <paramref name="entity" /> that holds it (<see cref="ValueProperties" />), which is not read here.
    /// </summary>
    public static UniquePart PartOf(INamedTypeSymbol entity, ITypeSymbol argument)
    {
        var part = UniqueShape.PartOf(entity, argument);
        return part.Kind == UniquePartKind.Unknown && argument is INamedTypeSymbol named && !AggregateShape.IsEntity(named)
            ? new UniquePart(UniquePartKind.Value, named)
            : part;
    }

    /// <summary>The public properties of <paramref name="entity" /> holding <paramref name="value" />, nullable aside.</summary>
    public static List<string> ValueProperties(INamedTypeSymbol entity, ITypeSymbol value) =>
        GeneratedModelShape.Properties(entity)
            .Where(p => !p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public &&
                        SymbolEqualityComparer.Default.Equals(Held(UniqueShape.ValueOrSelf(p.Type)), value))
            .Select(static p => p.Name)
            .ToList();

    /// <summary>Whether <paramref name="range" /> is a range of two columns: a record deriving from <c>Range</c>, or a <c>DateRange</c>.</summary>
    public static bool IsRange(INamedTypeSymbol range)
    {
        for (var current = range; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Range" or "DateRange", ContainingType: null } && IsRaskValues(current))
            {
                return true;
            }
        }

        return false;
    }

    private static ITypeSymbol Held(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    private static bool IsRaskValues(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal);
}
