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
    ///     The <c>Unique&lt;…&gt;</c> type <paramref name="type" /> is, or derives from (RASK323 refuses a type of the app's
    ///     deriving from it), nullable aside; or null.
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
}
