using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The columns by which a row names an aggregate a type argument of <c>Unique&lt;T, …&gt;</c> or <c>Exclusive&lt;…&gt;</c>
///     names: the key to the parent that holds it in a collection, or its one reference to it — a <c>BelongsTo</c>, a
///     <c>HasOne</c> — or else a property named for it (<c>ProviderId</c>).
/// </summary>
internal static class RowKeys
{
    /// <summary>The columns, and whether they are the parent's key; or why there are none.</summary>
    /// <param name="entityType">The row's entity.</param>
    /// <param name="aggregate">The aggregate the type argument names.</param>
    /// <returns>The property names and whether they are the parent's, or the reason none are found.</returns>
    internal static (IReadOnlyList<string> Columns, bool IsParent, string? Why) Of(IReadOnlyEntityType entityType, Type aggregate)
    {
        var keys = entityType.GetForeignKeys().Where(k => aggregate.IsAssignableFrom(k.PrincipalEntityType.ClrType)).ToList();
        if (keys.Count == 1)
        {
            return ([.. keys[0].Properties.Select(static p => p.Name)], keys[0].PrincipalToDependent is { IsCollection: true }, null);
        }

        if (keys.Count > 1)
        {
            return ([], false, $"names {aggregate.Name}, which the row refers to more than once");
        }

        return Named(entityType, aggregate);
    }

    /// <summary>
    ///     The same for the <paramref name="occurrence" />-th of <paramref name="count" /> times the type arguments name
    ///     <paramref name="aggregate" />: written as often as the row refers to it, each takes the next of its references, in
    ///     the order the row declares them (<c>Unique&lt;Fueling, Fueling, SupplyPart&gt;</c> over <c>From</c>, then <c>To</c>).
    /// </summary>
    internal static (IReadOnlyList<string> Columns, bool IsParent, string? Why) Of(IReadOnlyEntityType entityType, Type aggregate, int occurrence, int count)
    {
        if (count <= 1)
        {
            return Of(entityType, aggregate);
        }

        var keys = entityType.GetForeignKeys()
            .Where(k => aggregate.IsAssignableFrom(k.PrincipalEntityType.ClrType))
            .OrderBy(k => Declared(entityType, k))
            .ThenBy(static k => k.Properties[0].Name, StringComparer.Ordinal)
            .ToList();
        return keys.Count == count
            ? ([.. keys[occurrence].Properties.Select(static p => p.Name)], keys[occurrence].PrincipalToDependent is { IsCollection: true }, null)
            : ([], false, $"names {aggregate.Name} {count} times, but the row refers to it {keys.Count} times");
    }

    // Where the row declares the reference: its BelongsTo's place among the row's own, else its property's.
    private static int Declared(IReadOnlyEntityType entityType, IReadOnlyForeignKey key)
    {
        var column = key.Properties[0].Name;
        var place = 0;
        foreach (var declaration in BelongsToKeys.DeclaredBy(entityType.ClrType))
        {
            if (string.Equals(declaration.KeyName, column, StringComparison.Ordinal))
            {
                return place;
            }

            place++;
        }

        return (key.Properties[0].PropertyInfo ?? key.DependentToPrincipal?.PropertyInfo)?.MetadataToken ?? int.MaxValue;
    }

    private static (IReadOnlyList<string> Columns, bool IsParent, string? Why) Named(IReadOnlyEntityType entityType, Type aggregate) =>
        entityType.FindProperty(aggregate.Name + "Id") is { } named
            ? ([named.Name], false, null)
            : ([], false, $"names {aggregate.Name}, which the row neither belongs to nor refers to");
}
