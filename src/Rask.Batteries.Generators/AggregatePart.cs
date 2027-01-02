using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators;

/// <summary>
///     Whether a generator can register one of an aggregate's private conventions (<c>On(E)</c>, <c>OnDelete()</c>) from a
///     <c>file</c> class beside it, reaching the method through an <c>[UnsafeAccessor]</c>: a non-generic class declared
///     directly in a namespace. No <c>partial</c> is needed.
/// </summary>
internal static class AggregatePart
{
    /// <summary>Why a part cannot be added to <paramref name="aggregate" />, or null when it can.</summary>
    public static string? Problem(INamedTypeSymbol aggregate)
    {
        if (aggregate.ContainingType is not null)
        {
            return "it is nested in another type — declare it directly in a namespace";
        }

        return aggregate.IsGenericType ? "it is generic" : null;
    }
}
