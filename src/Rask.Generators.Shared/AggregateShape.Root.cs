using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

// What makes a class an aggregate, by itself: the quick-fixes ask it too, which need nothing else of the shape.
internal static partial class AggregateShape
{
    private const string RaskDataNamespace = "Rask.Data";
    private const string AggregateBase = "Aggregate";

    /// <summary>Whether <paramref name="symbol" /> derives from <c>Rask.Data.Aggregate&lt;TId&gt;</c>.</summary>
    public static bool IsAggregate(ITypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: AggregateBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRaskDataType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal);
}
