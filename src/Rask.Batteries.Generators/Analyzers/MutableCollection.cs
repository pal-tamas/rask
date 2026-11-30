using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     Which collections hand their caller <c>Add</c> and <c>Remove</c>: the ones that implement <c>ICollection&lt;T&gt;</c>,
///     less those that implement it only to throw. Read alike by RASK085 and RASK193, so the two agree on what is mutable.
/// </summary>
internal static class MutableCollection
{
    /// <summary>The <c>T</c> of the <c>ICollection&lt;T&gt;</c> <paramref name="type" /> is or implements, or null when it is not a mutable collection.</summary>
    /// <param name="type">The type a property is declared as.</param>
    /// <returns>The element type, or null.</returns>
    public static ITypeSymbol? ElementOf(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named || IsReadOnlyByDesign(named))
        {
            return null;
        }

        return named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_ICollection_T
            ? named.TypeArguments[0]
            : named.AllInterfaces
                .FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_ICollection_T)
                ?.TypeArguments[0];
    }

    // Implements ICollection<T> and throws from every mutator — reporting one would ask the author to wrap a
    // collection that is already read-only.
    private static bool IsReadOnlyByDesign(INamedTypeSymbol type)
    {
        var ns = type.ContainingNamespace?.ToDisplayString();

        // Rask.Data's HasMany<TChild> is changed only by the aggregate that declares it, which RASK180 holds it to.
        return (ns is "Rask.Data" && type.Name is "HasMany" && type.Arity == 1)
               || ns is "System.Collections.Immutable" or "System.Collections.Frozen"
               || (ns is "System.Collections.ObjectModel"
                   && type.Name is "ReadOnlyCollection" or "ReadOnlyObservableCollection" or "ReadOnlySet");
    }
}
